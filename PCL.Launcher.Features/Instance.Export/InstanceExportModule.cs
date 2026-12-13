using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Instance;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Instance.Export;

/// <summary>Registers the independently installed instance.export feature.</summary>
public sealed class InstanceExportModule : ILauncherFeatureModule
{
    public string Id => "instance.export";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionExport,
            "Instance.Left.Export",
            "lucide/package",
            "game",
            3,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceExport>(sp),
            refresh: true));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
