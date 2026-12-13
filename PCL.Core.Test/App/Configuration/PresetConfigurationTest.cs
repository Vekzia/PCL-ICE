using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.App.Configuration;
using PCL.Core.App.Configuration.Storage;

namespace PCL.Core.Test.App.Configuration;

[TestClass]
[DoNotParallelize]
public class PresetConfigurationTest
{
    [TestCleanup]
    public void Cleanup() => ConfigurationPolicy.Reset();

    [TestMethod]
    public void FixedValue_OverridesFilesAndBlocksDirectProviderWrites()
    {
        var file = new MemoryFileProvider("preset-test");
        file.Set("LaunchRamCustom", 1);
        var storage = new FileConfigStorage(file) { PolicySource = ConfigSource.Local };
        try
        {
            ConfigurationPolicy.Apply(new PresetConfigurationPolicy(Path.GetTempPath(), [Rule("LaunchRamCustom", ConfigSource.Local, 25)]));
            Assert.IsTrue(storage.GetValue<int>("LaunchRamCustom", out var value));
            Assert.AreEqual(25, value);
            storage.SetValue("LaunchRamCustom", 3);
            storage.Delete("LaunchRamCustom");
            file.Set("LaunchRamCustom", 4);
            Assert.IsTrue(storage.GetValue<int>("LaunchRamCustom", out value));
            Assert.AreEqual(25, value);
            Assert.IsTrue(storage.Exists("LaunchRamCustom"));
        }
        finally { storage.Stop(); }
        Assert.AreEqual(4, file.Get<int>("LaunchRamCustom"));
    }

    [TestMethod]
    public void ConfigItem_CachedValueAndBypassWriteRespectPresetRevision()
    {
        var file = new MemoryFileProvider("preset-cache");
        file.Set("A", 1);
        var storage = new FileConfigStorage(file) { PolicySource = ConfigSource.Local };
        try
        {
            var item = new ConfigItem<int>("A", 0, ConfigSource.Local);
            typeof(ConfigItem<int>).GetField("<_Provider>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(item, storage);
            Assert.AreEqual(1, item.GetValue());
            ConfigurationPolicy.Apply(new PresetConfigurationPolicy(Path.GetTempPath(), [Rule("A", ConfigSource.Local, 42)]));
            Assert.AreEqual(42, item.GetValue());
            Assert.IsFalse(item.SetValue(5, forceNewValue: true, bypassCache: true));
            Assert.IsFalse(item.Reset());
            ConfigurationPolicy.Reset();
            Assert.AreEqual(1, item.GetValue());
        }
        finally { storage.Stop(); }
    }

    [TestMethod]
    public void InstanceRule_RebasesAndOverridesWildcardWithoutLockingRuntimeState()
    {
        var root = Path.Combine(Path.GetTempPath(), "preset-" + Guid.NewGuid().ToString("N"));
        var policy = new PresetConfigurationPolicy(root,
        [
            Rule("VersionRamCustom", ConfigSource.GameInstance, 10),
            Rule("VersionRamCustom", ConfigSource.GameInstance, 20) with { Instance = ".minecraft/versions/test" }
        ]);
        Assert.IsTrue(policy.TryGetForcedValue("VersionRamCustom", ConfigSource.GameInstance, Path.Combine(root, ".minecraft", "versions", "test"), out var value));
        Assert.AreEqual(20, value.GetInt32());
        Assert.IsTrue(policy.TryGetForcedValue("VersionRamCustom", ConfigSource.GameInstance, Path.Combine(root, ".minecraft", "versions", "other"), out value));
        Assert.AreEqual(10, value.GetInt32());
        Assert.IsTrue(policy.CanWrite("LaunchInstanceSelect", ConfigSource.Local, null));
        Assert.IsTrue(policy.CanWrite("Profile", ConfigSource.SharedEncrypt, null));
    }

    [TestMethod]
    public void InvalidAndCredentialRules_FailBeforeInstalling()
    {
        var root = Path.GetTempPath();
        Assert.ThrowsExactly<InvalidDataException>(() => new PresetConfigurationPolicy(root, [Rule("Profile", ConfigSource.SharedEncrypt, "secret")]));
        Assert.ThrowsExactly<InvalidDataException>(() => new PresetConfigurationPolicy(root,
            [Rule("A", ConfigSource.GameInstance, 1) with { Instance = "../outside" }]));
        Assert.ThrowsExactly<InvalidDataException>(() => new PresetConfigurationPolicy(root, [Rule("A", ConfigSource.Local, 1), Rule("A", ConfigSource.Local, 2)]));
        Assert.ThrowsExactly<InvalidDataException>(() => new PresetConfigurationPolicy(root, [Rule("A", ConfigSource.Local, 1) with { Instance = "instance" }]));
    }

    [TestMethod]
    public void PresetFile_RoundTripsAndRejectsUnknownOrMissingSchema()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        try
        {
            new DistributionPreset { Settings = [Rule("LaunchRamCustom", ConfigSource.Local, 12)] }.Write(path);
            DistributionPreset.ReadAndApply(File.ReadAllBytes(path), Path.GetTempPath());
            Assert.IsTrue(ConfigurationPolicy.TryGetForced<int>("LaunchRamCustom", ConfigSource.Local, null, out var value));
            Assert.AreEqual(12, value);
            File.WriteAllText(path, "{\"schemaVersion\":2,\"settings\":[]}");
            Assert.ThrowsExactly<InvalidDataException>(() => DistributionPreset.Read(path));
            File.WriteAllText(path, "{\"settings\":[]}");
            Assert.ThrowsExactly<JsonException>(() => DistributionPreset.Read(path));
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void InstanceTrailingSeparator_AndRootRelativeJavaCannotBypassPreset()
    {
        var root = Path.Combine(Path.GetTempPath(), "ice-preset-root");
        var instance = Path.Combine(root, ".minecraft", "versions", "test");
        var policy = new PresetConfigurationPolicy(root,
        [
            Rule("VersionRamCustom", ConfigSource.GameInstance, 20) with { Instance = ".minecraft/versions/test" },
            Rule("LaunchArgumentJavaSelect", ConfigSource.Shared, "root:Java/bin/java.exe")
        ]);
        Assert.IsFalse(policy.CanWrite("VersionRamCustom", ConfigSource.GameInstance, instance + Path.DirectorySeparatorChar));
        if (OperatingSystem.IsWindows()) Assert.IsFalse(policy.CanWrite("VersionRamCustom", ConfigSource.GameInstance, instance + Path.AltDirectorySeparatorChar));
        Assert.IsTrue(policy.TryGetForcedValue("LaunchArgumentJavaSelect", ConfigSource.Shared, null, out var java));
        Assert.AreEqual(Path.Combine(root, "Java", "bin", "java.exe"), java.GetString());
    }

    [TestMethod]
    [DataRow("{\"schemaVersion\":1,\"settings\":[{\"key\":\"LaunchRamCustom\",\"value\":12}]}")]
    [DataRow("{\"schemaVersion\":1,\"settings\":[{\"key\":\"LaunchRamCustom\",\"source\":2,\"value\":12}]}")]
    [DataRow("{\"schemaVersion\":1,\"settings\":[{\"key\":\"LaunchRamCustom\",\"source\":\"local\",\"value\":12}]}")]
    [DataRow("{\"schemaVersion\":2,\"schemaVersion\":1,\"settings\":[]}")]
    public void StrictPreset_RejectsMissingScopeNumericScopeAndDuplicateFields(string json)
    {
        Assert.ThrowsExactly<JsonException>(() => DistributionPreset.Read(System.Text.Encoding.UTF8.GetBytes(json)));
    }

    [TestMethod]
    public void PreferenceMetadata_ValidatesSourceAndTypeBeforeProvidersStart()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => new DistributionPreset { Settings = [Rule("LaunchRamCustom", ConfigSource.Shared, 12)] }.Validate(Path.GetTempPath()));
        Assert.ThrowsExactly<InvalidDataException>(() => new DistributionPreset { Settings = [Rule("LaunchRamCustom", ConfigSource.Local, "bad")] }.Validate(Path.GetTempPath()));
        Assert.ThrowsExactly<InvalidDataException>(() => new DistributionPreset { Settings = [Rule("Profile", ConfigSource.Local, "bad")] }.Validate(Path.GetTempPath()));
    }

    private static FixedConfigurationValue Rule<T>(string key, ConfigSource source, T value) => new(key, source, JsonSerializer.SerializeToElement(value));
}
