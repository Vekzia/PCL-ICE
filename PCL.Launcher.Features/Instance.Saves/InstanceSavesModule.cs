using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Instance;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Instance.Saves;

/// <summary>Registers the independently installed instance.saves feature.</summary>
public sealed class InstanceSavesModule : ILauncherFeatureModule
{
    public string Id => "instance.saves";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageInstanceSavesLeft>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddRoot(new PageDescriptor(PageIds.VersionSaves, "Main.Title.SaveManagement", null, null, 210d, SubPageIds.VersionSavesInfo, [], [],
            (sp, descriptor) => ActivatorUtilities.CreateInstance<VersionSavesHost>(sp, descriptor)));
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionWorld,
            "Instance.Left.Saves",
            "lucide/globe",
            "resources",
            4,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceSaves>(sp),
            refresh: true,
            logoScale: 0.95d));
        pages.AddSubPage(Sub(
            PageIds.VersionSaves,
            SubPageIds.VersionSavesInfo,
            "Instance.Saves.Left.Info",
            "lucide/info",
            null,
            0,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceSavesInfo>(sp)));
        pages.AddSubPage(Sub(
            PageIds.VersionSaves,
            SubPageIds.VersionSavesDatapack,
            "Instance.Saves.Left.Datapack",
            "lucide/file-archive",
            null,
            1,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceSavesDatapack>(sp),
            () => PageInstanceSavesLeftViewModel.IsDatapackTabVisible,
            true));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
