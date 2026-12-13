using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PCL.Core.App.Branding;

/// <summary>Exact package identity used to keep Full/Lite and RID assets separate.</summary>
public sealed record IceReleaseTarget(string Flavor, string Rid, string Runtime)
{
    public void Validate()
    {
        if (Flavor is not ("full" or "lite")
            || string.IsNullOrEmpty(Rid) || !Regex.IsMatch(Rid, @"\A(win|linux|osx)-(x64|arm64)\z")
            || Runtime != (Flavor == "full" ? "self-contained" : "framework-dependent"))
            throw new JsonException("Invalid Ice package target.");
    }
}

public sealed record IceReleaseAsset
{
    [JsonRequired, JsonPropertyName("flavor")] public string Flavor { get; init; } = "";
    [JsonRequired, JsonPropertyName("rid")] public string Rid { get; init; } = "";
    [JsonRequired, JsonPropertyName("runtime")] public string Runtime { get; init; } = "";
    [JsonRequired, JsonPropertyName("sha256")] public string Sha256 { get; init; } = "";
    [JsonRequired, JsonPropertyName("url")] public string Url { get; init; } = "";
    [JsonRequired, JsonPropertyName("size")] public long Size { get; init; }

    [JsonIgnore] public IceReleaseTarget Target => new(Flavor, Rid, Runtime);

    public void Validate()
    {
        Target.Validate();
        if (string.IsNullOrEmpty(Sha256) || !Regex.IsMatch(Sha256, @"\A[0-9a-fA-F]{64}\z") || Size <= 0)
            throw new JsonException("Release asset requires SHA-256 and positive size.");
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            throw new JsonException("Release asset requires an absolute HTTPS URL without credentials or a fragment.");
    }
}

public sealed record IceRelease
{
    [JsonRequired, JsonPropertyName("channel")] public string Channel { get; init; } = "";
    [JsonRequired, JsonPropertyName("version")] public string Version { get; init; } = "";
    [JsonRequired, JsonPropertyName("versionCode")] public int VersionCode { get; init; }
    [JsonRequired, JsonPropertyName("publishedAt")] public DateTimeOffset PublishedAt { get; init; }
    [JsonRequired, JsonPropertyName("changelog")] public IceLocalizedText Changelog { get; init; } = new();
    [JsonRequired, JsonPropertyName("assets")] public List<IceReleaseAsset> Assets { get; init; } = [];

    public IceReleaseAsset SelectAsset(IceReleaseTarget target)
    {
        target.Validate();
        var matching = Assets?.Where(asset => asset is not null && asset.Target == target).ToArray();
        if (matching?.Length != 1) throw new JsonException("Exactly one matching Ice release asset is required.");
        matching[0].Validate();
        return matching[0];
    }
}

public sealed record IceReleaseCatalog
{
    [JsonRequired, JsonPropertyName("schemaVersion")] public int SchemaVersion { get; init; } = 1;
    [JsonRequired, JsonPropertyName("brandId")] public string BrandId { get; init; } = IceBrandProfile.Id;
    [JsonRequired, JsonPropertyName("repository")] public string Repository { get; init; } = IceBrandProfile.DefaultRepository;
    [JsonRequired, JsonPropertyName("releases")] public List<IceRelease> Releases { get; init; } = [];

    public static IceReleaseCatalog Parse(string json, string repository)
    {
        IceAnnouncementDocument.RejectDuplicateProperties(json);
        var catalog = JsonSerializer.Deserialize<IceReleaseCatalog>(json, IceAnnouncementDocument.JsonOptions)
            ?? throw new JsonException("Release catalog is empty.");
        catalog.Validate(repository);
        return catalog;
    }

    public void Validate(string repository)
    {
        if (SchemaVersion != 1 || BrandId != IceBrandProfile.Id || Repository != repository || Releases is null || Releases.Count > 100)
            throw new JsonException("Release catalog identity, schema or count is invalid.");
        var versions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var release in Releases)
        {
            if (release is null || release.Channel is not ("stable" or "beta") || release.VersionCode <= 0 || release.PublishedAt == default
                || string.IsNullOrEmpty(release.Version) || !Regex.IsMatch(release.Version, @"\A\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?\z")
                || !versions.Add(release.Channel + "/" + release.Version) || release.Changelog is null || release.Assets is null || release.Assets.Count is < 1 or > 24)
                throw new JsonException("Invalid or duplicate Ice release.");
            release.Changelog.Validate("changelog");
            var targets = new HashSet<IceReleaseTarget>();
            foreach (var asset in release.Assets)
            {
                if (asset is null) throw new JsonException("Release asset is null.");
                asset.Validate();
                if (!targets.Add(asset.Target)) throw new JsonException("Duplicate Ice release asset target.");
            }
        }
    }

    public IceRelease? SelectLatest(string channel, IceReleaseTarget target)
    {
        target.Validate();
        return Releases.Where(release => release.Channel == channel && release.Assets.Any(asset => asset.Target == target))
            .OrderByDescending(release => release.VersionCode).FirstOrDefault();
    }
}
