using PCL.Core.App;
using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Tools;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Tools.Link;

/// <summary>Registers the independently installed tools.link feature.</summary>
public sealed class ToolsLinkModule : ILauncherFeatureModule
{
    public string Id => "tools.link";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(Sub(
            PageIds.Tools,
            SubPageIds.ToolsGameLink,
            "Tools.Left.Lobby",
            "lucide/link-2",
            "multiplayer",
            0,
            (sp, _) => ActivatorUtilities.CreateInstance<PageToolsGameLink>(sp),
            refresh: true,
            visible: () => !Config.Preference.Hide.ToolsGameLink));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
