using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace PCL.Core.App.Branding;

/// <summary>Ice-owned services and repository links. Game/vendor endpoints are intentionally outside this catalog.</summary>
public sealed class EndpointCatalog
{
    public static EndpointCatalog Current { get; } = FromEnvironment(IceBrandProfile.Current);

    public EndpointCatalog(IceBrandProfile brand, Uri? operationsRoot = null, string? telemetryDsn = null,
        IEnumerable<Uri>? linkServers = null, Uri? lobbyReport = null)
    {
        Brand = brand;
        Repository = new Uri("https://github.com/" + brand.RepositorySlug);
        ApiRepository = new Uri("https://api.github.com/repos/" + brand.RepositorySlug + "/");
        OperationsRoot = RequireHttps(operationsRoot ?? new Uri(
            $"https://raw.githubusercontent.com/{brand.RepositorySlug}/{brand.OperationsRef}/ops/"));
        TelemetryDsn = ParseTelemetryDsn(telemetryDsn);
        LinkServers = Array.AsReadOnly((linkServers ?? []).Select(RequireHttps).Distinct().ToArray());
        LobbyReport = lobbyReport is null ? null : RequireHttps(lobbyReport);
    }

    public IceBrandProfile Brand { get; }
    public Uri Repository { get; }
    public Uri ApiRepository { get; }
    public Uri OperationsRoot { get; }
    public Uri Releases => new(Repository.AbsoluteUri + "/releases");
    public Uri LatestRelease => new(Releases.AbsoluteUri + "/latest");
    public Uri Issues => new(Repository.AbsoluteUri + "/issues");
    public Uri NewIssue => new(Issues.AbsoluteUri + "/new/choose");
    public Uri IssuesApi => new(ApiRepository, "issues?state=all&sort=created&per_page=100");
    public Uri Contributors => new(Repository.AbsoluteUri + "/graphs/contributors");
    public Uri ContributorsApi => new(ApiRepository, "contributors");
    public Uri PullRequests => new(Repository.AbsoluteUri + "/pulls");
    public Uri Discussions => new(Repository.AbsoluteUri + "/discussions");
    public Uri Help => new(Repository.AbsoluteUri + "/blob/" + Brand.OperationsRef + "/docs/README.md");
    public Uri Privacy => new(Repository.AbsoluteUri + "/blob/" + Brand.OperationsRef + "/docs/PRIVACY.md");
    public Uri Translation => new(Repository.AbsoluteUri + "/blob/" + Brand.OperationsRef + "/docs/TRANSLATING.md");
    public Uri CustomHomepageHelp => new(Repository.AbsoluteUri + "/blob/" + Brand.OperationsRef + "/docs/HOMEPAGE.md");
    public Uri Announcements => new(OperationsRoot, "announcements/v1.json");
    public Uri ReleaseCatalog => new(OperationsRoot, "releases/v1.json");
    public string? TelemetryDsn { get; }
    public IReadOnlyList<Uri> LinkServers { get; }
    public Uri? LobbyReport { get; }
    public bool IsTelemetryConfigured => TelemetryDsn is not null;
    public bool IsLinkConfigured => LinkServers.Count > 0;

    public Uri Homepage(string? languageCode) => new(OperationsRoot,
        "homepage/" + (languageCode?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true ? "zh-CN" : "en-US") + ".axaml");

    public string AnnouncementNamespace(IceReleaseTarget target)
    {
        target.Validate();
        var sourceHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Announcements.AbsoluteUri)))[..16];
        return $"{Brand.CacheNamespace}/{target.Flavor}/{target.Rid}/{sourceHash}";
    }

    public static Uri RequireHttps(Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("An absolute HTTPS endpoint without credentials or a fragment is required.", nameof(uri));
        return uri;
    }

    private static string? ParseTelemetryDsn(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length == 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0
            || uri.AbsolutePath.Trim('/').Length == 0) return null;
        return uri.AbsoluteUri;
    }

    private static EndpointCatalog FromEnvironment(IceBrandProfile brand)
    {
        Uri? ReadUri(string name) => Uri.TryCreate(Environment.GetEnvironmentVariable(name), UriKind.Absolute, out var uri)
            ? RequireHttps(uri) : null;
        var servers = (Environment.GetEnvironmentVariable("PCL_ICE_LINK_SERVERS") ?? "")
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => RequireHttps(new Uri(value)));
        return new EndpointCatalog(brand, ReadUri("PCL_ICE_OPS_ROOT"),
            Environment.GetEnvironmentVariable("PCL_ICE_SENTRY_DSN"), servers, ReadUri("PCL_ICE_LOBBY_REPORT"));
    }
}
