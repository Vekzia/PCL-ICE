using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Instance;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Instance.Settings;

/// <summary>Registers the independently installed instance.settings feature.</summary>
public sealed class InstanceSettingsModule : ILauncherFeatureModule
{
    public string Id => "instance.settings";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageInstanceOverallViewModel>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionOverall,
            "Instance.Left.Overview",
            "lucide/layout-dashboard",
            "game",
            0,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceOverall>(sp),
            logoScale: 0.95d));
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionSetup,
            "Instance.Left.Settings",
            "lucide/settings",
            "game",
            1,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceSetup>(sp),
            reset: "Instance.Left.InitializeSettings.ConfirmTitle"));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
