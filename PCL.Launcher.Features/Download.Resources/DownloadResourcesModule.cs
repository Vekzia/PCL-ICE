using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Download;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Download.Resources;

/// <summary>Registers the independently installed download.resources feature.</summary>
public sealed class DownloadResourcesModule : ILauncherFeatureModule
{
    public string Id => "download.resources";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageDownloadCompDetail>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddRoot(new PageDescriptor(PageIds.CompDetail, "Download.Left.CommunityResources", null, null, 0d, null, [], [],
            (sp, _) => ActivatorUtilities.CreateInstance<CompDetailHost>(sp)));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadMod,
            "Download.Left.Mod",
            "lucide/puzzle",
            "community",
            1,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadCompPage>(sp, Comp.CompType.Mod),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadPack,
            "Download.Left.Modpack",
            "lucide/package",
            "community",
            2,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadCompPage>(sp, Comp.CompType.ModPack),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadDataPack,
            "Download.Left.DataPack",
            "lucide/file-archive",
            "community",
            3,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadCompPage>(sp, Comp.CompType.DataPack),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadResourcePack,
            "Download.Left.ResourcePack",
            "lucide/layers",
            "community",
            4,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadCompPage>(
                    sp,
                    Comp.CompType.ResourcePack),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadShader,
            "Download.Left.Shader",
            "lucide/sparkles",
            "community",
            5,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadCompPage>(sp, Comp.CompType.Shader),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadWorld,
            "Download.Left.World",
            "lucide/globe",
            "community",
            6,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageDownloadCompPage>(sp, Comp.CompType.World),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.Download,
            SubPageIds.DownloadCompFavorites,
            "Download.Left.Favorites",
            "lucide/heart",
            "community",
            7,
            (sp, _) => ActivatorUtilities.CreateInstance<PageDownloadCompFavorites>(sp)));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
