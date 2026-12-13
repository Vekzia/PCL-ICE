using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.App.Configuration;
using PCL.Launcher.Authoring;
using PCL.Launcher.Contracts;

namespace PCL.Core.Test.Authoring;

[TestClass]
[DoNotParallelize]
public sealed class AuthoringServiceTest
{
    [TestMethod]
    public async Task Export_CopiesOnlySelectedClosureAndLocksPreset()
    {
        using var fixture = new TemplateFixture();
        var service = new AuthoringService(fixture.Root, "authoring-test");
        var output = fixture.Output;
        var preset = new DistributionPreset { Settings = [new("LaunchRamCustom", ConfigSource.Local, JsonSerializer.SerializeToElement(23))] };
        var result = await service.ExportAsync(new AuthoringRequest { Destination = output, ModuleIds = ["download.versions"], Preset = preset });
        CollectionAssert.AreEqual(new[] { "support.install-ui", "download.versions" }, result.Manifest.Modules.Select(x => x.Id).ToArray());
        Assert.IsTrue(File.Exists(Path.Combine(output, "PCL.Launcher.dll")));
        Assert.IsTrue(File.Exists(Path.Combine(output, "modules", "download.versions", "Download.dll")));
        Assert.IsFalse(Directory.Exists(Path.Combine(output, "modules", "settings.launch")));
        Assert.IsFalse(File.Exists(Path.Combine(output, "unlisted.dll")));
        Assert.IsFalse(Directory.Exists(Path.Combine(output, "IceData")));
        Assert.IsNotNull(result.Manifest.Preset);
        FeatureModuleLoader.Validate(output, result.Manifest, new("authoring-test", "win-x64", "framework-dependent"));
        try
        {
            DistributionPreset.ReadAndApply(Path.Combine(output, DistributionPreset.FileName), Path.Combine(output, "IceData"));
            Assert.IsTrue(ConfigurationPolicy.TryGetForced<int>("LaunchRamCustom", ConfigSource.Local, null, out var value));
            Assert.AreEqual(23, value);
            Assert.IsFalse(ConfigurationPolicy.CanWrite("LaunchRamCustom", ConfigSource.Local));
        }
        finally { ConfigurationPolicy.Reset(); }
    }

    [TestMethod]
    public async Task MinimalExport_HasNoFeatureFilesAndKeepsSourcesIntact()
    {
        using var fixture = new TemplateFixture();
        var service = new AuthoringService(fixture.Root, "authoring-test");
        var original = File.ReadAllBytes(Path.Combine(fixture.Root, FeatureManifest.FileName));
        var result = await service.ExportAsync(new AuthoringRequest { Destination = fixture.Output, ModuleIds = [] });
        Assert.HasCount(0, result.Manifest.Modules);
        Assert.IsFalse(Directory.Exists(Path.Combine(fixture.Output, "modules")));
        CollectionAssert.AreEqual(original, File.ReadAllBytes(Path.Combine(fixture.Root, FeatureManifest.FileName)));
    }

    [TestMethod]
    public async Task Export_DataCredentialsAreOptInAndExistingDestinationIsPreserved()
    {
        using var fixture = new TemplateFixture();
        var service = new AuthoringService(fixture.Root, "authoring-test");
        var data = Path.Combine(fixture.Parent, "data");
        Directory.CreateDirectory(Path.Combine(data, "Shared"));
        Directory.CreateDirectory(Path.Combine(data, "Temp"));
        File.WriteAllText(Path.Combine(data, "Shared", "config.v1.json"), "{}");
        File.WriteAllText(Path.Combine(data, "Shared", "credentials.v1.vault"), "encrypted-test-canary");
        File.WriteAllText(Path.Combine(data, "Temp", "stale.tmp"), "stale");
        await service.ExportAsync(new AuthoringRequest { Destination = fixture.Output, ModuleIds = [], SourceDataRoot = data });
        Assert.IsTrue(File.Exists(Path.Combine(fixture.Output, "IceData", "Shared", "config.v1.json")));
        Assert.IsFalse(File.Exists(Path.Combine(fixture.Output, "IceData", "Shared", "credentials.v1.vault")));
        Assert.IsFalse(Directory.Exists(Path.Combine(fixture.Output, "IceData", "Temp")));
        await Assert.ThrowsExactlyAsync<IOException>(() => service.ExportAsync(new AuthoringRequest { Destination = fixture.Output, ModuleIds = [] }));
        var withCredentials = fixture.Output + "-credentials";
        await service.ExportAsync(new AuthoringRequest { Destination = withCredentials, ModuleIds = [], SourceDataRoot = data, IncludeCredentials = true });
        Assert.AreEqual("encrypted-test-canary", File.ReadAllText(Path.Combine(withCredentials, "IceData", "Shared", "credentials.v1.vault")));
    }

    [TestMethod]
    public async Task ChangedTemplateAndCancellation_LeaveNoPublishedOrStagingOutput()
    {
        using var fixture = new TemplateFixture();
        var service = new AuthoringService(fixture.Root, "authoring-test");
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => service.ExportAsync(new AuthoringRequest { Destination = fixture.Output, ModuleIds = [] }, cancellationToken: canceled.Token));
        File.AppendAllText(Path.Combine(fixture.Root, "PCL.Launcher.dll"), "changed");
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => service.ExportAsync(new AuthoringRequest { Destination = fixture.Output, ModuleIds = [] }));
        Assert.IsFalse(Directory.Exists(fixture.Output));
        Assert.HasCount(0, Directory.GetDirectories(fixture.Parent, ".ice-authoring-*"));
    }

    [TestMethod]
    public void Template_MixedBuildMissingDependencyAndTraversalAreRejected()
    {
        using var fixture = new TemplateFixture();
        Assert.ThrowsExactly<InvalidDataException>(() => new AuthoringService(fixture.Root, "other-build"));
        var manifest = FeatureManifest.Read(Path.Combine(fixture.Root, FeatureManifest.FileName));
        (manifest with { Modules = manifest.Modules.Where(x => !x.Id.StartsWith("support.")).ToArray() }).Write(Path.Combine(fixture.Root, FeatureManifest.FileName));
        Assert.ThrowsExactly<InvalidDataException>(() => new AuthoringService(fixture.Root, "authoring-test"));
        (manifest with { BaseFiles = [new() { Path = "../outside", Sha256 = new string('0', 64) }] }).Write(Path.Combine(fixture.Root, FeatureManifest.FileName));
        Assert.ThrowsExactly<InvalidDataException>(() => new AuthoringService(fixture.Root, "authoring-test"));
    }

    [TestMethod]
    public async Task RuntimeStateAndCredentials_AreExcludedFromPresetRecipes()
    {
        using var fixture = new TemplateFixture();
        var service = new AuthoringService(fixture.Root, "authoring-test");
        foreach (var key in new[] { "LaunchInstanceSelect", "SystemLaunchCount", "CacheSavedPageVersion", "Profile" })
        {
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => service.ExportAsync(new AuthoringRequest
            {
                Destination = fixture.Output, ModuleIds = [],
                Preset = new() { Settings = [new(key, ConfigSource.Local, JsonSerializer.SerializeToElement("value"))] }
            }));
        }
    }

    [TestMethod]
    public async Task Export_RejectsRealLegacyKeysAndSensitiveConfigWithoutPublishing()
    {
        using var fixture = new TemplateFixture();
        var service = new AuthoringService(fixture.Root, "authoring-test");
        var data = Path.Combine(fixture.Parent, "data"); Directory.CreateDirectory(Path.Combine(data, "Shared"));
        var legacy = Path.Combine(data, "Shared", "UserKey.bin");
        File.WriteAllText(legacy, "machine-bound-key-canary");
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => service.ExportAsync(new AuthoringRequest { Destination = fixture.Output, ModuleIds = [], SourceDataRoot = data }));
        File.Delete(legacy);
        var config = Path.Combine(data, "Shared", "config.v1.json");
        File.WriteAllText(config, "{\"Profile\":\"token-canary\",\"Profile\":\"\"}");
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => service.ExportAsync(new AuthoringRequest { Destination = fixture.Output, ModuleIds = [], SourceDataRoot = data }));
        Assert.IsFalse(Directory.Exists(fixture.Output));
        Assert.HasCount(0, Directory.GetDirectories(fixture.Parent, ".ice-authoring-*"));
    }

    [TestMethod]
    public async Task Export_RevalidatesCopiedConfigAndOmitsRealCacheLocations()
    {
        using var fixture = new TemplateFixture();
        var service = new AuthoringService(fixture.Root, "authoring-test");
        var data = Path.Combine(fixture.Parent, "data"); Directory.CreateDirectory(Path.Combine(data, "Shared"));
        var config = Path.Combine(data, "Shared", "config.v1.json"); File.WriteAllText(config, "{}");
        foreach (var relative in new[] { "Data/Log/canary.log", "Local/Operations/cache.json", "modules/removed/removed.dll" })
        {
            var path = Path.Combine(data, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, "do-not-export");
        }
        await service.ExportAsync(new AuthoringRequest { Destination = fixture.Output, ModuleIds = [], SourceDataRoot = data });
        Assert.IsFalse(Directory.Exists(Path.Combine(fixture.Output, "IceData", "Data", "Log")));
        Assert.IsFalse(Directory.Exists(Path.Combine(fixture.Output, "IceData", "Local")));
        Assert.IsFalse(Directory.Exists(Path.Combine(fixture.Output, "IceData", "modules")));
    }

    private sealed class TemplateFixture : IDisposable
    {
        public string Parent { get; } = Path.Combine(Path.GetTempPath(), "ice-authoring-test-" + Guid.NewGuid().ToString("N"));
        public string Root => Path.Combine(Parent, "template");
        public string Output => Path.Combine(Parent, "output");
        public TemplateFixture()
        {
            Directory.CreateDirectory(Root);
            var baseFile = MakeFile("PCL.Launcher.dll", "base-program");
            var support = MakeModule("support.install-ui", "Install.dll", []);
            var download = MakeModule("download.versions", "Download.dll", [support.Id]);
            var settings = MakeModule("settings.launch", "Settings.dll", []);
            new FeatureManifest { BuildId = "authoring-test", Rid = "win-x64", RuntimeFlavor = "framework-dependent", BaseFiles = [baseFile], Modules = [support, download, settings] }
                .Write(Path.Combine(Root, FeatureManifest.FileName));
            MakeFile("unlisted.dll", "never-copy");
            MakeFile("IceData/Shared/credentials.v1.vault", "never-copy-by-default");
        }
        private FeatureModuleManifest MakeModule(string id, string assembly, string[] requires)
        {
            var file = MakeFile("modules/" + id + "/" + assembly, "feature-" + id);
            return new() { Id = id, Version = "1.0.0", Assembly = file.Path, EntryType = "Fixture." + assembly.Replace(".dll", "Module"), Requires = requires, Files = [file] };
        }
        private FeatureFileManifest MakeFile(string path, string text)
        {
            var full = Path.Combine(Root, path); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllText(full, text);
            return new() { Path = path, Sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(full))) };
        }
        public void Dispose() => Directory.Delete(Parent, true);
    }
}
