using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Instance;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Instance.Screenshots;

/// <summary>Registers the independently installed instance.screenshots feature.</summary>
public sealed class InstanceScreenshotsModule : ILauncherFeatureModule
{
    public string Id => "instance.screenshots";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionScreenshot,
            "Instance.Left.Screenshots",
            "lucide/image",
            "resources",
            5,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceScreenshot>(sp),
            refresh: true,
            logoScale: 0.95d));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
