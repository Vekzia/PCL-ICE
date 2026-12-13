using PCL.Core.App.Configuration;
using PCL.Launcher.Contracts;

namespace PCL.Launcher.Authoring;

public sealed record AuthoringRequest
{
    public required string Destination { get; init; }
    public required IReadOnlyCollection<string> ModuleIds { get; init; }
    public DistributionPreset Preset { get; init; } = new();
    public string? SourceDataRoot { get; init; }
    public string? PresetSourceRoot { get; init; }
    public bool IncludeCredentials { get; init; }
}

public sealed record AuthoringProgress(string Phase, int Completed, int Total, string? RelativePath = null);
public sealed record AuthoringResult(string Destination, FeatureManifest Manifest, int FileCount, long TotalBytes);
