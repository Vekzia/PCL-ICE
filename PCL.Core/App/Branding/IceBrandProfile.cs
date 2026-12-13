using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCL.Core.App.Branding;

/// <summary>Identity of this independent distribution. Original author attributions are kept separately.</summary>
public sealed record IceBrandProfile
{
    public const string Id = "pcl-ice";
    public const string DefaultRepository = "Vekzia/PCL-ICE";

    public static IceBrandProfile Current { get; } = new();

    public string Name => "PCL Ice Edition";
    public string FullName => "Plain Craft Launcher Ice Edition";
    public string AppUserModelId => "Vekzia.PCL.IceEdition";
    public string PackageId => "pcl-ice-edition";
    public string CacheNamespace => Id + "/" + RepositorySlug.ToLowerInvariant();
    public string RepositorySlug { get; init; } = ReadRepository();
    public string OperationsRef { get; init; } = "dev";

    public string UserAgent => CreateUserAgent(Basics.VersionName);

    public string CreateUserAgent(string version, bool browserCompatible = false)
    {
        var safeVersion = string.Concat(version.Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'));
        if (safeVersion.Length == 0) safeVersion = "0.0.0";
        var product = $"PCL-Ice-Edition/{safeVersion} (+https://github.com/{RepositorySlug})";
        return browserCompatible ? "Mozilla/5.0 " + product : product;
    }

    private static string ReadRepository()
    {
        var repository = Environment.GetEnvironmentVariable("PCL_ICE_REPOSITORY")?.Trim();
        return repository is not null && Regex.IsMatch(repository, @"\A[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\z")
            ? repository
            : DefaultRepository;
    }
}
