using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.App.Branding;

namespace PCL.Core.Test.Branding;

[TestClass]
public sealed class IceOperationsTest
{
    private const string Repository = IceBrandProfile.DefaultRepository;
    private static readonly IceReleaseTarget Full = new("full", "win-x64", "self-contained");
    private static readonly IceReleaseTarget Lite = new("lite", "win-x64", "framework-dependent");
    private static IceLocalizedText Text() => new() { ["en-US"] = "English", ["zh-CN"] = "中文" };
    private static IceReleaseAsset Asset(IceReleaseTarget? target = null) => new()
    {
        Flavor = (target ?? Full).Flavor, Rid = (target ?? Full).Rid, Runtime = (target ?? Full).Runtime,
        Sha256 = new string('a', 64), Size = 1234,
        Url = "https://github.com/Vekzia/PCL-ICE/releases/download/v1.0.0/full.zip"
    };
    private static IceRelease Release(params IceReleaseAsset[] assets) => new()
    {
        Channel = "stable", Version = "1.0.0", VersionCode = 1,
        PublishedAt = DateTimeOffset.Parse("2026-01-01T00:00:00Z"), Changelog = Text(), Assets = [.. assets]
    };
    private static JsonObject CatalogJson() => JsonSerializer.SerializeToNode(new IceReleaseCatalog
    { Releases = [Release(Asset(), Asset(Lite))] })!.AsObject();
    private static IceAnnouncement Announcement() => new()
    {
        Id = "welcome", Revision = 1, PublishedAt = DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
        Title = Text(), Body = Text(), Actions =
        [
            new() { Text = Text(), Action = new() { Kind = IceAnnouncementActionKind.OpenFeature, Target = "download" } },
            new() { Text = Text(), Action = new() { Kind = IceAnnouncementActionKind.OpenUrl, Target = "https://example.com/help" } }
        ]
    };
    private static JsonObject AnnouncementJson() => JsonSerializer.SerializeToNode(new IceAnnouncementDocument
    { Announcements = [Announcement()] })!.AsObject();
    private static JsonObject FirstAsset(JsonObject json) => json["releases"]![0]!["assets"]![0]!.AsObject();
    private static void Reject(Action action)
    {
        try { action(); }
        catch (JsonException) { return; }
        Assert.Fail("Expected JsonException for malformed operations data.");
    }
    private static string Root => Environment.GetEnvironmentVariable("PCL_ICE_TEST_ROOT") ?? GetRoot();
    private static string GetRoot()
    {
        for (var path = new DirectoryInfo(AppContext.BaseDirectory); path is not null; path = path.Parent)
            if (Directory.Exists(Path.Combine(path.FullName, "ops"))) return path.FullName;
        throw new DirectoryNotFoundException("Repository root containing ops was not found.");
    }

    [TestMethod]
    public void ReleaseSelectionShouldRequireExactFlavorRidRuntime()
    {
        var full = Asset();
        var lite = Asset(Lite);
        var arm = Asset(new("full", "win-arm64", "self-contained"));
        var release = Release(full, lite, arm);
        Assert.AreSame(full, release.SelectAsset(Full));
        Assert.AreSame(lite, release.SelectAsset(Lite));
        Reject(() => release.SelectAsset(new("full", "linux-x64", "self-contained")));
        Reject(() => release.SelectAsset(new("full", "win-x64", "framework-dependent")));
        Reject(() => release.SelectAsset(new("Full", "win-x64", "self-contained")));
        Reject(() => release.SelectAsset(new("full", "WIN-X64", "self-contained")));
        Reject(() => Release(full, full).SelectAsset(Full));
        Reject(() => Release(full with { Sha256 = "" }).SelectAsset(Full));
    }

    [TestMethod]
    public void LatestReleaseShouldStayOnChannelAndTarget()
    {
        var first = Release(Asset());
        var newerLite = Release(Asset(Lite)) with { Version = "2.0.0", VersionCode = 2 };
        var beta = first with { Channel = "beta", Version = "3.0.0-beta.1", VersionCode = 3 };
        var catalog = new IceReleaseCatalog { Releases = [first, newerLite, beta] };
        catalog.Validate(Repository);
        Assert.AreSame(first, catalog.SelectLatest("stable", Full));
        Assert.AreSame(newerLite, catalog.SelectLatest("stable", Lite));
        Assert.AreSame(beta, catalog.SelectLatest("beta", Full));
        Assert.IsNull(catalog.SelectLatest("stable", new("full", "linux-arm64", "self-contained")));
    }

    [TestMethod]
    public void ReleaseAssetsShouldRejectInvalidTargetsHashSizeAndUrl()
    {
        var cases = new (string Field, JsonNode? Value)[]
        {
            ("flavor", "ce"), ("flavor", "Full"), ("flavor", null),
            ("rid", "win-x86"), ("rid", "linux-musl-x64"), ("rid", null),
            ("runtime", "framework-dependent"), ("runtime", null),
            ("sha256", ""), ("sha256", new string('a', 63)), ("sha256", new string('z', 64)), ("sha256", null),
            ("size", 0), ("size", -1), ("url", "http://example.com/file"),
            ("url", "not a URI"), ("url", "/file.zip"), ("url", null),
            ("url", "https://user@example.com/file"), ("url", "https://example.com/file#fragment")
        };
        foreach (var (field, value) in cases)
        {
            var json = CatalogJson();
            FirstAsset(json)[field] = value?.DeepClone();
            Reject(() => IceReleaseCatalog.Parse(json.ToJsonString(), Repository));
        }
        var uppercase = CatalogJson();
        FirstAsset(uppercase)["sha256"] = new string('A', 64);
        IceReleaseCatalog.Parse(uppercase.ToJsonString(), Repository);
    }

    [TestMethod]
    public void ReleaseCatalogShouldRequireIdentityAndAllAssetFields()
    {
        foreach (var field in new[] { "schemaVersion", "brandId", "repository", "releases" })
        {
            var json = CatalogJson(); json.Remove(field);
            Reject(() => IceReleaseCatalog.Parse(json.ToJsonString(), Repository));
        }
        foreach (var field in new[] { "flavor", "rid", "runtime", "sha256", "url", "size" })
        {
            var json = CatalogJson(); FirstAsset(json).Remove(field);
            Reject(() => IceReleaseCatalog.Parse(json.ToJsonString(), Repository));
        }
        foreach (var (field, value) in new[] { ("brandId", "pcl-ce"), ("repository", "PCL-Community/PCL2-CE") })
        {
            var json = CatalogJson(); json[field] = value;
            Reject(() => IceReleaseCatalog.Parse(json.ToJsonString(), Repository));
        }
        var duplicate = CatalogJson();
        duplicate["releases"]![0]!["assets"]!.AsArray().Add(FirstAsset(duplicate).DeepClone());
        Reject(() => IceReleaseCatalog.Parse(duplicate.ToJsonString(), Repository));
        var unknown = CatalogJson(); unknown["fallback"] = "https://example.com/ce.json";
        Reject(() => IceReleaseCatalog.Parse(unknown.ToJsonString(), Repository));
    }

    [TestMethod]
    public void OperationsDocumentsShouldRejectDuplicatePropertiesAtAnyDepth()
    {
        Reject(() => IceReleaseCatalog.Parse(CatalogJson().ToJsonString().Replace("\"schemaVersion\":1", "\"schemaVersion\":2,\"schemaVersion\":1", StringComparison.Ordinal), Repository));
        Reject(() => IceReleaseCatalog.Parse(CatalogJson().ToJsonString().Replace("\"flavor\":\"full\"", "\"flavor\":\"lite\",\"flavor\":\"full\"", StringComparison.Ordinal), Repository));
        Reject(() => IceAnnouncementDocument.Parse(AnnouncementJson().ToJsonString().Replace("\"schemaVersion\":1", "\"schemaVersion\":2,\"schemaVersion\":1", StringComparison.Ordinal), Repository));
        Reject(() => IceAnnouncementDocument.Parse(AnnouncementJson().ToJsonString().Replace("\"kind\":\"OpenFeature\"", "\"kind\":\"RunCommand\",\"kind\":\"OpenFeature\"", StringComparison.Ordinal), Repository));
    }

    [TestMethod]
    public void OperationsDocumentsShouldRejectExplicitNullNodes()
    {
        foreach (var path in new[] { "releases", "releases.0", "releases.0.assets", "releases.0.assets.0", "releases.0.changelog" })
        {
            var json = CatalogJson(); SetNull(json, path);
            Reject(() => IceReleaseCatalog.Parse(json.ToJsonString(), Repository));
        }
        foreach (var path in new[] { "announcements", "announcements.0", "announcements.0.title", "announcements.0.body",
                     "announcements.0.actions", "announcements.0.actions.0", "announcements.0.actions.0.action",
                     "announcements.0.actions.0.text", "announcements.0.flavors", "announcements.0.rids" })
        {
            var json = AnnouncementJson(); SetNull(json, path);
            Reject(() => IceAnnouncementDocument.Parse(json.ToJsonString(), Repository));
        }
    }

    private static void SetNull(JsonNode json, string path)
    {
        var parts = path.Split('.'); var node = json;
        foreach (var part in parts[..^1]) node = node is JsonArray ? node[int.Parse(part)]! : node[part]!;
        if (node is JsonArray array) array[int.Parse(parts[^1])] = null;
        else node[parts[^1]] = null;
    }

    [TestMethod]
    public void AnnouncementShouldHideMissingFeaturesAndKeepUrlActions()
    {
        var item = Announcement();
        Assert.AreEqual(1, item.GetAvailableActions(null).Count);
        Assert.AreEqual(IceAnnouncementActionKind.OpenUrl, item.GetAvailableActions(null)[0].Action.Kind);
        var missing = new Navigator(false);
        Assert.AreEqual(1, item.GetAvailableActions(missing).Count);
        Assert.AreEqual(0, missing.OpenCount, "Availability checks must not navigate.");
        var available = new Navigator(true);
        Assert.AreEqual(2, item.GetAvailableActions(available).Count);
        Assert.AreEqual(0, available.OpenCount);
        Assert.IsFalse(new IceAnnouncementAction { Kind = IceAnnouncementActionKind.OpenUrl, Target = "javascript:alert(1)" }.IsAvailable(null));
    }

    [TestMethod]
    public void AnnouncementShouldRejectUntypedMissingAndMalformedActions()
    {
        foreach (var value in new JsonNode?[] { JsonValue.Create(0), JsonValue.Create(1), JsonValue.Create("openurl"), JsonValue.Create("RunCommand"), null })
        {
            var json = AnnouncementJson(); json["announcements"]![0]!["actions"]![0]!["action"]!["kind"] = value?.DeepClone();
            Reject(() => IceAnnouncementDocument.Parse(json.ToJsonString(), Repository));
        }
        foreach (var field in new[] { "kind", "target" })
        {
            var json = AnnouncementJson(); json["announcements"]![0]!["actions"]![0]!["action"]!.AsObject().Remove(field);
            Reject(() => IceAnnouncementDocument.Parse(json.ToJsonString(), Repository));
        }
        foreach (var target in new string?[] { "../download", "Download", "file:///tmp/x", "", null })
        {
            var json = AnnouncementJson(); json["announcements"]![0]!["actions"]![0]!["action"]!["target"] = target;
            Reject(() => IceAnnouncementDocument.Parse(json.ToJsonString(), Repository));
        }
        foreach (var target in new[] { "http://example.com", "https://user@example.com", "file:///tmp/x" })
        {
            var json = AnnouncementJson(); json["announcements"]![0]!["actions"]![1]!["action"]!["target"] = target;
            Reject(() => IceAnnouncementDocument.Parse(json.ToJsonString(), Repository));
        }
    }

    [TestMethod]
    public void AnnouncementShouldRequireIdentityAndLocalizedContent()
    {
        foreach (var field in new[] { "schemaVersion", "brandId", "repository", "announcements" })
        {
            var json = AnnouncementJson(); json.Remove(field);
            Reject(() => IceAnnouncementDocument.Parse(json.ToJsonString(), Repository));
        }
        foreach (var field in new[] { "id", "revision", "publishedAt", "title", "body" })
        {
            var json = AnnouncementJson(); json["announcements"]![0]!.AsObject().Remove(field);
            Reject(() => IceAnnouncementDocument.Parse(json.ToJsonString(), Repository));
        }
        var foreign = AnnouncementJson(); foreign["repository"] = "PCL-Community/PCL2-CE";
        Reject(() => IceAnnouncementDocument.Parse(foreign.ToJsonString(), Repository));
        var missingChinese = AnnouncementJson(); missingChinese["announcements"]![0]!["body"]!.AsObject().Remove("zh-CN");
        Reject(() => IceAnnouncementDocument.Parse(missingChinese.ToJsonString(), Repository));
        var nullExtraLocale = AnnouncementJson(); nullExtraLocale["announcements"]![0]!["title"]!["fr-FR"] = null;
        Reject(() => IceAnnouncementDocument.Parse(nullExtraLocale.ToJsonString(), Repository));
    }

    [TestMethod]
    public void AnnouncementFilteringAndReceiptsShouldRespectPackageAndRevision()
    {
        var item = Announcement() with { Flavors = ["full"], Rids = ["win-x64"], ExpiresAt = DateTimeOffset.Parse("2027-01-01T00:00:00Z") };
        var now = DateTimeOffset.Parse("2026-06-01T00:00:00Z");
        Assert.IsTrue(item.Matches("full", "win-x64", now));
        Assert.IsFalse(item.Matches("lite", "win-x64", now));
        Assert.IsFalse(item.Matches("full", "win-arm64", now));
        Assert.IsFalse(item.Matches("full", "win-x64", item.PublishedAt.AddSeconds(-1)));
        Assert.IsFalse(item.Matches("full", "win-x64", item.ExpiresAt!.Value));
        Assert.AreNotEqual(item.ReceiptId("ice/full/win-x64"), (item with { Revision = 2 }).ReceiptId("ice/full/win-x64"));
        Assert.AreNotEqual(item.ReceiptId("ice/full/win-x64"), item.ReceiptId("ice/lite/win-x64"));
        Assert.AreEqual("中文", item.Title.Resolve("zh-TW"));
        Assert.AreEqual("English", item.Title.Resolve("fr-FR"));
    }

    [TestMethod]
    public void DefaultEndpointsShouldStayOnForkAndOptionalServicesOff()
    {
        var endpoints = new EndpointCatalog(new IceBrandProfile { RepositorySlug = Repository });
        Assert.AreEqual("https://github.com/Vekzia/PCL-ICE", endpoints.Repository.AbsoluteUri);
        Assert.AreEqual("https://raw.githubusercontent.com/Vekzia/PCL-ICE/dev/ops/announcements/v1.json", endpoints.Announcements.AbsoluteUri);
        Assert.IsTrue(endpoints.ReleaseCatalog.AbsoluteUri.EndsWith("/ops/releases/v1.json", StringComparison.Ordinal));
        Assert.IsTrue(endpoints.Homepage("zh-TW").AbsoluteUri.EndsWith("/ops/homepage/zh-CN.axaml", StringComparison.Ordinal));
        Assert.IsNull(endpoints.TelemetryDsn);
        Assert.IsFalse(endpoints.IsTelemetryConfigured);
        Assert.IsFalse(endpoints.IsLinkConfigured);
        Assert.AreEqual(0, endpoints.LinkServers.Count);
        Assert.IsNull(endpoints.LobbyReport);
        var sourceB = new EndpointCatalog(endpoints.Brand, new Uri("https://other.example.com/ops/"));
        Assert.AreNotEqual(endpoints.AnnouncementNamespace(Full), sourceB.AnnouncementNamespace(Full));
        Assert.AreNotEqual(endpoints.AnnouncementNamespace(Full), endpoints.AnnouncementNamespace(Lite));
        Assert.AreNotEqual(endpoints.AnnouncementNamespace(Full), endpoints.AnnouncementNamespace(new("full", "win-arm64", "self-contained")));
        foreach (var dsn in new[] { "http://key@example.com/1", "https://example.com/1", "https://key@example.com/", "https://key@example.com/1?query" })
            Assert.IsNull(new EndpointCatalog(IceBrandProfile.Current, telemetryDsn: dsn).TelemetryDsn);
        Assert.IsTrue(new EndpointCatalog(IceBrandProfile.Current, telemetryDsn: "https://key@example.com/1").IsTelemetryConfigured);
    }

    [TestMethod]
    public void CheckedInOperationsFixturesShouldValidate()
    {
        var announcements = IceAnnouncementDocument.Parse(File.ReadAllText(Path.Combine(Root, "ops/announcements/v1.json")), Repository);
        Assert.IsNotEmpty(announcements.Announcements);
        var live = IceReleaseCatalog.Parse(File.ReadAllText(Path.Combine(Root, "ops/releases/v1.json")), Repository);
        Assert.IsEmpty(live.Releases, "No fake production assets should be published.");
        var example = IceReleaseCatalog.Parse(File.ReadAllText(Path.Combine(Root, "ops/releases/catalogue.example.json")), Repository);
        Assert.AreEqual(4, example.Releases.Single().Assets.Count);
    }

    [TestMethod]
    public async Task CacheShouldFallBackOnlyToValidatedSameSourceAndPackage()
    {
        var root = Path.Combine(Path.GetTempPath(), "ice-operations-" + Guid.NewGuid().ToString("N"));
        var handler = new Handler { Payload = AnnouncementJson().ToJsonString() };
        using var http = new HttpClient(handler);
        var brand = new IceBrandProfile { RepositorySlug = Repository };
        var endpoints = new EndpointCatalog(brand, new Uri("https://example.com/ice/"));
        try
        {
            var client = new IceOperationsClient(http, endpoints, root);
            await client.GetAnnouncementsAsync(Full);
            handler.Payload = "{\"announcements\":null}";
            Assert.AreEqual(1, (await client.GetAnnouncementsAsync(Full)).Announcements.Count);
            handler.Fail = true;
            Assert.AreEqual(1, (await client.GetAnnouncementsAsync(Full)).Announcements.Count);
            await RejectNetwork(() => client.GetAnnouncementsAsync(Lite));
            await RejectNetwork(() => client.GetAnnouncementsAsync(new("full", "win-arm64", "self-contained")));
            await RejectNetwork(() => new IceOperationsClient(http, new EndpointCatalog(brand, new Uri("https://other.example.com/ice/")), root).GetAnnouncementsAsync(Full));
            await RejectNetwork(() => new IceOperationsClient(http, new EndpointCatalog(brand with { RepositorySlug = "Other/Fork" }, endpoints.OperationsRoot), root).GetAnnouncementsAsync(Full));
            Assert.IsTrue(handler.Requests.All(uri => uri.Host is "example.com" or "other.example.com"), "A failure must not request any fallback host.");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [TestMethod]
    public async Task InvalidReleaseUrlsShouldUseValidatedCacheRatherThanEscapeParsing()
    {
        var root = Path.Combine(Path.GetTempPath(), "ice-releases-" + Guid.NewGuid().ToString("N"));
        var handler = new Handler { Payload = CatalogJson().ToJsonString() };
        using var http = new HttpClient(handler);
        try
        {
            var client = new IceOperationsClient(http, new EndpointCatalog(new IceBrandProfile { RepositorySlug = Repository }), root);
            await client.GetReleasesAsync(Full);
            var json = CatalogJson(); FirstAsset(json)["url"] = "bad URI"; handler.Payload = json.ToJsonString();
            Assert.AreEqual(1, (await client.GetReleasesAsync(Full)).Releases.Count);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static async Task RejectNetwork(Func<Task<IceAnnouncementDocument>> action)
    {
        try { await action(); }
        catch (HttpRequestException) { return; }
        Assert.Fail("A source/package with no cache must retain the network failure.");
    }
    private sealed class Navigator(bool available) : IIceFeatureNavigator
    {
        public int OpenCount { get; private set; }
        public bool IsAvailable(string featureId) => available && featureId == "download";
        public bool TryOpen(string featureId) { OpenCount++; return IsAvailable(featureId); }
    }
    private sealed class Handler : HttpMessageHandler
    {
        public string Payload { get; set; } = "";
        public bool Fail { get; set; }
        public List<Uri> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            if (Fail) throw new HttpRequestException("Test network failure");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(Payload, Encoding.UTF8, "application/json") });
        }
    }
}
