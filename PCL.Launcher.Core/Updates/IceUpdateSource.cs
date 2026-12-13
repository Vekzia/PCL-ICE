using PCL.Core.App;
using PCL.Core.App.Branding;
using PCL.Core.App.Localization;
using PCL.Core.IO.Net;
using PCL.Core.Utils;

namespace PCL;

/// <summary>The sole update source for Ice. Package selection is exact and archives are installed manually.</summary>
public class IceUpdateSource : IUpdateSource
{
    private IceReleaseCatalog? _catalog;
    private readonly object _gate = new();
    private IceOperationsClient Client => new(NetworkService.GetClient(), EndpointCatalog.Current,
        Path.Combine(Paths.SharedLocalData, "Operations"));

    public string SourceName { get; set; } = "PCL Ice Edition / GitHub";
    public bool IsAvailable() => true;

    public bool RefreshCache()
    {
        var catalog = Client.GetReleasesAsync(IceOperationsContext.Target).GetAwaiter().GetResult();
        lock (_gate) _catalog = catalog;
        return true;
    }

    public VersionDataModel GetLatestVersion(UpdateSourceChannel channel, UpdateArch arch)
    {
        var target = IceOperationsContext.Target;
        if (target.Rid.EndsWith(arch == UpdateArch.Arm64 ? "-arm64" : "-x64", StringComparison.Ordinal) is false)
            throw new InvalidOperationException("The requested architecture does not match this Ice package.");
        if (_catalog is null) RefreshCache();
        IceRelease? release;
        lock (_gate) release = _catalog!.SelectLatest(channel == UpdateSourceChannel.Beta ? "beta" : "stable", target);
        if (release is null) throw new IceReleaseUnavailableException();
        var asset = release.SelectAsset(target);
        return new VersionDataModel
        {
            VersionName = release.Version,
            VersionCode = release.VersionCode,
            Sha256 = asset.Sha256,
            Changelog = release.Changelog.Resolve(LocalizationService.CurrentLanguage.Code),
            Source = SourceName,
            DownloadUrl = asset.Url,
            Flavor = asset.Flavor,
            Rid = asset.Rid,
            Runtime = asset.Runtime
        };
    }

    public bool IsLatest(UpdateSourceChannel channel, UpdateArch arch, SemVer currentVersion, int currentVersionCode)
    {
        var release = GetLatestVersion(channel, arch);
        return currentVersion >= SemVer.Parse(release.VersionName);
    }

    public VersionAnnouncementDataModel GetAnnouncementList()
    {
        var target = IceOperationsContext.Target;
        var document = Client.GetAnnouncementsAsync(target).GetAwaiter().GetResult();
        var language = LocalizationService.CurrentLanguage.Code;
        return new VersionAnnouncementDataModel
        {
            Content = document.Announcements.Where(item => item.Matches(target.Flavor, target.Rid, DateTimeOffset.UtcNow))
                .Select(item =>
                {
                    var actions = item.GetAvailableActions(PCL.Core.Platform.ApplicationRuntime.GetService<IIceFeatureNavigator>());
                    return new VersionAnnouncementContentModel
                    {
                        Id = item.ReceiptId(EndpointCatalog.Current.AnnouncementNamespace(target)),
                        Title = item.Title.Resolve(language),
                        Detail = item.Body.Resolve(language),
                        Date = item.PublishedAt.ToString("O"),
                        Btn1 = ConvertButton(actions.ElementAtOrDefault(0), language),
                        Btn2 = ConvertButton(actions.ElementAtOrDefault(1), language)
                    };
                }).ToList()
        };
    }

    private static AnnouncementBtnInfoModel? ConvertButton(IceAnnouncementButton? button, string language) =>
        button is null || !button.Action.IsAvailable(PCL.Core.Platform.ApplicationRuntime.GetService<IIceFeatureNavigator>())
            ? null : new AnnouncementBtnInfoModel { Text = button.Text.Resolve(language), Action = button.Action };

    public List<Loading.LoaderBase> GetDownloadLoader(UpdateSourceChannel channel, UpdateArch arch, string output) =>
        throw new NotSupportedException(Lang.Text("Ice.Update.Manual"));
}

public sealed class IceReleaseUnavailableException() : InvalidOperationException(Lang.Text("Ice.Update.NoRelease"));
