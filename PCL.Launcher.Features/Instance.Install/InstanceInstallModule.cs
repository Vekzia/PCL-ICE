using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Instance;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Instance.Install;

/// <summary>Registers the independently installed instance.install feature.</summary>
public sealed class InstanceInstallModule : ILauncherFeatureModule
{
    public string Id => "instance.install";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionInstall,
            "Instance.Left.Install",
            "lucide/wrench",
            "game",
            2,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceInstall>(sp),
            refresh: true,
            logoScale: 0.87d));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
