using PCL.Core.Utils;

namespace PCL;

/// <summary>Compatibility facade with exactly one Ice-owned source and no distribution fallback.</summary>
public sealed class UpdatesWrapperModel : IUpdateSource
{
    private readonly IceUpdateSource _source;
    public UpdatesWrapperModel(IEnumerable<IUpdateSource> sources)
    {
        var configured = sources.OfType<IceUpdateSource>().ToArray();
        _source = configured.Length == 1 ? configured[0] : new IceUpdateSource();
    }
    public string SourceName { get => _source.SourceName; set => _source.SourceName = value; }
    public bool IsAvailable() => _source.IsAvailable();
    public bool RefreshCache() => _source.RefreshCache();
    public VersionDataModel GetLatestVersion(UpdateSourceChannel channel, UpdateArch arch) => _source.GetLatestVersion(channel, arch);
    public bool IsLatest(UpdateSourceChannel channel, UpdateArch arch, SemVer version, int code) => _source.IsLatest(channel, arch, version, code);
    public VersionAnnouncementDataModel GetAnnouncementList() => _source.GetAnnouncementList();
    public List<Loading.LoaderBase> GetDownloadLoader(UpdateSourceChannel channel, UpdateArch arch, string output) => _source.GetDownloadLoader(channel, arch, output);
    public Task<bool> IsLatestAsync(UpdateSourceChannel channel, UpdateArch arch, SemVer version, int code) => Task.Run(() => IsLatest(channel, arch, version, code));
}
