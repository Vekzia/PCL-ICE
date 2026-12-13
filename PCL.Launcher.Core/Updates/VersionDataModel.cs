namespace PCL;

public class VersionDataModel
{
    public string? DownloadUrl { get; set; }
    public string? Flavor { get; set; }
    public string? Rid { get; set; }
    public string? Runtime { get; set; }
    public string Changelog { get; set; } = null!;
    public string Sha256 { get; set; } = null!;
    public string Source { get; set; } = null!;
    public int VersionCode { get; set; }
    public string VersionName { get; set; } = null!;
}