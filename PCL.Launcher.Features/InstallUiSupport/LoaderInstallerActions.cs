using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using PCL.Core.App.Localization;
using PCL.Core.IO;
using PCL.Core.UI;
using PCL.Core.UI.Hints;
using PCL.Navigation;
using PCL.Network;
using PCL.Network.Loaders;
using PCL.UI.Controls;

namespace PCL.Views.Pages.Download;

/// <summary>Shared installer save operations, independent of the optional download page.</summary>
public static class LoaderInstallerActions
{
    public static async Task SaveInstallerAsync(
        IEnumerable<string> urls,
        string fileName,
        string? filterKey)
    {
        try
        {
            var urlList = urls.Where(url => !string.IsNullOrWhiteSpace(url)).Distinct().ToList();
            if (urlList.Count == 0)
            {
                HintService.Show(Hints.Error(Lang.Text("Download.Error.OperationFailed")));
                return;
            }

            var target = await SystemDialogs.SelectSaveFileAsync(
                Lang.Text("Download.Version.SelectSaveLocation"),
                fileName,
                filterKey is null ? "*.jar|*.jar" : Lang.Text(filterKey));
            if (string.IsNullOrEmpty(target))
                return;

            var loader = new Loading.LoaderCombo<string>(
                Lang.Text("Minecraft.Download.Stage.DownloadMainFile"),
                [
                    new LoaderDownload(
                        Lang.Text("Minecraft.Download.Stage.DownloadMainFile"),
                        [new DownloadFile(urlList, target, new FileChecker(1024 * 64))])
                    {
                        ProgressWeight = 1d
                    }
                ])
            {
                OnStateChanged = instance => OnSaveStateChanged(instance)
            };
            loader.Start();
            Loading.LoaderTaskbarAdd(loader);
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, "开始加载器安装器下载失败");
            HintService.Show(Hints.Error(Lang.Text("Download.Error.OperationFailed")));
        }
    }

    private static void OnSaveStateChanged(Loading.LoaderBase loader)
    {
        switch (loader.State)
        {
            case LoadState.Finished:
                HintService.Show(
                    Hints.Success($"{loader.name}{Lang.Text("Common.Status.Success")}"));
                break;
            case LoadState.Failed:
                HintService.Show(
                    Hints.Error(
                        $"{loader.name}{Lang.Text("Common.Status.Failure")}{loader.Error?.Message}"));
                break;
            case LoadState.Aborted:
                HintService.Show(
                    Hints.Info($"{loader.name}{Lang.Text("Common.Status.Cancelled")}"));
                break;
        }
    }

    public static void SaveLabyMod(bool isSnapshot)
    {
        _ = SaveInstallerAsync(
            [
                isSnapshot
                    ? "https://releases.labymod.net/api/v1/installer/snapshot/java"
                    : "https://releases.labymod.net/api/v1/installer/production/java"
            ],
            isSnapshot ? "LabyMod4SnapshotInstaller.jar" : "LabyMod4ProductionInstaller.jar",
            "Download.Version.Installer.LabyMod.Filter");
    }

    public static void SaveForgelike(GameDownload.DlForgeVersionEntry entry)
    {
        var inherit = entry.Inherit.Replace("-", "_");
        var fileName =
            $"{inherit}-{entry.FileVersion}/forge-{inherit}-{entry.FileVersion}-{entry.Category}.{entry.FileExtension}";
        _ = SaveInstallerAsync(
            [
                $"https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/{fileName}",
                $"https://files.minecraftforge.net/maven/net/minecraftforge/forge/{fileName}"
            ],
            $"forge-{entry.Inherit}-{entry.FileVersion}-{entry.Category}.{entry.FileExtension}",
            null);
    }

    public static string GetForgelikeChangelogUrl(GameDownload.DlForgelikeEntry entry)
    {
        return entry switch
        {
            GameDownload.DlNeoForgeListEntry neo => $"{neo.UrlBase}-changelog.txt",
            GameDownload.DlCleanroomListEntry cleanroom => $"{cleanroom.UrlBase}-changelog.txt",
            _ => string.Empty
        };
    }

    public static void SaveForgelikeEntry(GameDownload.DlForgelikeEntry entry)
    {
        switch (entry)
        {
            case GameDownload.DlNeoForgeListEntry neo:
                _ = SaveInstallerAsync(
                    [
                        $"{neo.UrlBase.Replace(
                            "maven.neoforged.net/releases",
                            "bmclapi2.bangbang93.com/maven")}-installer.jar",
                        $"{neo.UrlBase}-installer.jar"
                    ],
                    $"neoforge-{neo.ApiName}-installer.jar",
                    null);
                break;
            case GameDownload.DlCleanroomListEntry cleanroom:
                _ = SaveInstallerAsync(
                    [$"{cleanroom.UrlBase}-installer.jar"],
                    $"cleanroom-{cleanroom.ApiName}-installer.jar",
                    null);
                break;
        }
    }

    public static void SaveOptiFine(GameDownload.DlOptiFineListEntry entry)
    {
        var inherit = entry.Inherit ?? string.Empty;
        var displayName = entry.DisplayName ?? string.Empty;
        var bmclapiInherit = inherit is "1.8" or "1.9" ? $"{inherit}.0" : inherit;
        var url = entry.IsPreview
            ? $"https://bmclapi2.bangbang93.com/optifine/{bmclapiInherit}/HD_U_{displayName.Replace($"{inherit} ", "").Replace(" ", "/")}"
            : $"https://bmclapi2.bangbang93.com/optifine/{bmclapiInherit}/HD_U/{displayName.Replace($"{inherit} ", "")}";
        _ = SaveInstallerAsync(
            [url, $"https://optifine.net/adloadx?f={entry.NameFile}"],
            entry.NameFile ?? $"OptiFine-{displayName}.jar",
            null);
    }

    public static void SaveLiteLoader(GameDownload.DlLiteLoaderListEntry entry)
    {
        _ = SaveInstallerAsync(
            GetLiteLoaderUrls(entry),
            entry.FileName ?? "liteloader-installer.jar",
            null);
    }

    private static string[] GetLiteLoaderUrls(GameDownload.DlLiteLoaderListEntry entry)
    {
        var inherit = entry.Inherit ?? "";
        if (!entry.IsLegacy)
            return
            [
                $"http://jenkins.liteloader.com/job/LiteLoaderInstaller%20{inherit}/lastSuccessfulBuild/artifact/{(inherit == "1.8" ? "ant/dist/" : "build/libs/")}{entry.FileName}"
            ];
        return inherit switch
        {
            "1.7.10" =>
                ["https://dl.liteloader.com/redist/1.7.10/liteloader-installer-1.7.10-04.jar"],
            "1.7.2" => ["https://dl.liteloader.com/redist/1.7.2/liteloader-installer-1.7.2-04.jar"],
            "1.6.4" => ["https://dl.liteloader.com/redist/1.6.4/liteloader-installer-1.6.4-01.jar"],
            "1.6.2" => ["https://dl.liteloader.com/redist/1.6.2/liteloader-installer-1.6.2-04.jar"],
            "1.5.2" => ["https://dl.liteloader.com/redist/1.5.2/liteloader-installer-1.5.2-01.jar"],
            _ => []
        };
    }
}
