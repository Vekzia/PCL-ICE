using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Instance;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Instance.Servers;

/// <summary>Registers the independently installed instance.servers feature.</summary>
public sealed class InstanceServersModule : ILauncherFeatureModule
{
    public string Id => "instance.servers";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionServer,
            "Instance.Left.Servers",
            "lucide/server",
            "resources",
            11,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceServer>(sp),
            refresh: true,
            logoScale: 0.85d));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
