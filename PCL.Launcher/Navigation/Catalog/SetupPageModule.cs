using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Views.Pages.Setup;
using PCL.Views.Shell;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Navigation.Catalog;

public sealed class SetupPageModule : IPageModule
{
public IReadOnlyList<PageDescriptor> Pages { get; } =
    [
        new(
            PageIds.Setup,
            "Setup.Left.Category.Game",
            "lucide/settings",
            MainTab.Setup,
            152d,
            SubPageIds.SetupLaunch,
            [
                new PageGroupDescriptor("game", "Setup.Left.Category.Game", 0),
                new PageGroupDescriptor("tools", "Setup.Left.Category.Tools", 1),
                new PageGroupDescriptor("launcher", "Setup.Left.Category.Launcher", 2),
                new PageGroupDescriptor("about", "Setup.Left.Category.About", 3)
            ],
            [],
            (sp, descriptor) => ActivatorUtilities.CreateInstance<PageSetupHost>(sp, descriptor))
    ];

    public IReadOnlyList<MainTabDescriptor> MainTabs { get; } =
    [
        new(
            MainTab.Setup,
            PageIds.Setup,
            "Main.Tab.Settings",
            "lucide/settings",
            2,
            1.1d)
        {
            IsVisible = () => HiddenFeatureState.ForceShow
                || !Config.Preference.Hide.PageSetup
        }
    ];
}