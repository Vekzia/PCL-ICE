using PCL.Core.App;
using PCL.Core.App.Branding;
using PCL.Core.App.Localization;
using PCL.Core.Utils;
using PCL.Core.Utils.OS;

namespace PCL;

/// <summary>Ice checks its own catalog and directs users to whole-package replacement, preserving portable data.</summary>
public static class UpdateManager
{
    public static bool isUpdateWaitingRestart;
    public static UpdatesWrapperModel remoteServer = new([new IceUpdateSource()]);
    public static Loading.LoaderCombo<JsonObject>? updateLoader;
    public static Loading.LoaderTask<int, int> serverLoader = new(
        Lang.Text("Update.Service.PclCe"), _ => LoadOnlineInfo(), priority: ThreadPriority.BelowNormal);
    public static bool SupportsInAppUpdate => false;
    public static bool IsCurrentVersionBeta => LauncherCommon.VersionBaseName.Contains("beta", StringComparison.OrdinalIgnoreCase)
        || Config.Update.UpdateChannel == UpdateChannel.Beta;

    public static UpdateEnums.VersionStatus GetVersionStatus()
    {
        try
        {
            return remoteServer.IsLatest(IsCurrentVersionBeta ? UpdateSourceChannel.Beta : UpdateSourceChannel.Stable,
                SystemInfo.IsArm64System ? UpdateArch.Arm64 : UpdateArch.X64,
                SemVer.Parse(LauncherCommon.VersionBaseName), LauncherCommon.VersionCode)
                ? UpdateEnums.VersionStatus.Latest : UpdateEnums.VersionStatus.NotLatest;
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, "[Ice] No usable Ice update catalog; upstream update sources are disabled.");
            return UpdateEnums.VersionStatus.Unknown;
        }
    }

    public static void UpdateStart(UpdateEnums.UpdateType type, string? receivedKey = null, bool forceValidated = false)
    {
        if (type != UpdateEnums.UpdateType.PromptOnly)
        {
            LauncherUi.Interaction?.ShowHint(Lang.Text("Ice.Update.Manual"));
            LauncherUi.Interaction?.OpenWebsite(EndpointCatalog.Current.Releases.AbsoluteUri);
            return;
        }
        LauncherCommon.RunInNewThread(() =>
        {
            if (GetVersionStatus() != UpdateEnums.VersionStatus.NotLatest) return;
            if (UpdateUi.Current?.ShowMessageBox(Lang.Text("Ice.Update.Manual"), Lang.Text("Update.Title"),
                Lang.Text("Setup.Update.OpenDownload"), Lang.Text("Common.Action.Cancel")) == 1)
                LauncherUi.Interaction?.OpenWebsite(EndpointCatalog.Current.Releases.AbsoluteUri);
        }, "Ice Update Check");
    }

    public static void UpdateRestart(bool restart, bool showHint = true)
    {
        isUpdateWaitingRestart = false;
        if (showHint) LauncherUi.Interaction?.ShowHint(Lang.Text("Ice.Update.Manual"));
    }

    internal static void DownloadLatestPcl(Loading.LoaderBase? loaderToSyncProgress = null) =>
        throw new NotSupportedException(Lang.Text("Ice.Update.Manual"));

    private static void LoadOnlineInfo()
    {
        if (Config.Update.UpdateMode != LauncherAutoUpdateBehavior.Disable) UpdateStart(UpdateEnums.UpdateType.PromptOnly);
        AnnouncementService.Load();
    }

    public static void ShowCeAnnounce() => UpdateUi.Current?.ShowMessageBox(
        Lang.Text("Ice.Brand.Independent"), IceBrandProfile.Current.Name, Lang.Text("Common.Action.Confirm"));
}
