using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Download;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Download.Versions;

/// <summary>Registers the independently installed download.versions feature.</summary>
public sealed class DownloadVersionsModule : ILauncherFeatureModule
{
    public string Id => "download.versions";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadInstall,
            "Download.Left.Minecraft",
            "lucide/boxes",
            "minecraft",
            0,
            (sp, _) => ActivatorUtilities.CreateInstance<PageDownloadInstall>(sp),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadClient,
            "Download.Left.Minecraft",
            "lucide/package",
            "install",
            8,
            (sp, _) => ActivatorUtilities.CreateInstance<PageDownloadClient>(sp),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadOptiFine,
            "Download.Left.Optifine",
            "lucide/gauge",
            "install",
            9,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadLoaderPage>(
                    sp,
                    DownloadLoaderKind.OptiFine),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadForge,
            "Download.Left.Forge",
            "lucide/anvil",
            "install",
            10,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadLoaderPage>(
                    sp,
                    DownloadLoaderKind.Forge),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadNeoForge,
            "Download.Left.NeoForge",
            "lucide/cat",
            "install",
            11,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadLoaderPage>(
                    sp,
                    DownloadLoaderKind.NeoForge),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadCleanroom,
            "Download.Left.Cleanroom",
            "lucide/flask-conical",
            "install",
            12,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadLoaderPage>(
                    sp,
                    DownloadLoaderKind.Cleanroom),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadFabric,
            "Download.Left.Fabric",
            "lucide/scroll",
            "install",
            13,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadLoaderPage>(
                    sp,
                    DownloadLoaderKind.Fabric),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadLegacyFabric,
            "Download.Left.LegacyFabric",
            "lucide/scroll",
            "install",
            14,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadLoaderPage>(
                    sp,
                    DownloadLoaderKind.LegacyFabric),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadLabyMod,
            "Download.Left.LabyMod",
            "lucide/box",
            "install",
            15,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadLoaderPage>(
                    sp,
                    DownloadLoaderKind.LabyMod),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadLiteLoader,
            "Download.Left.LiteLoader",
            "lucide/egg",
            "install",
            16,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadLoaderPage>(
                    sp,
                    DownloadLoaderKind.LiteLoader),
            refresh: true));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
