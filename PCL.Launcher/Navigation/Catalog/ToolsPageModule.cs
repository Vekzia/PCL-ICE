using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Views.Pages.Tools;
using PCL.Views.Shell;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Navigation.Catalog;

public sealed class ToolsPageModule : IPageModule
{
    public IReadOnlyList<PageDescriptor> Pages { get; } =
    [
        new(
            PageIds.Tools,
            "Tools.Left.Lobby",
            "lucide/wrench",
            MainTab.Tools,
            150d,
            SubPageIds.ToolsGameLink,
            [
                new PageGroupDescriptor("multiplayer", "Tools.Left.Multiplayer", 0),
                new PageGroupDescriptor("utilities", "Tools.Left.Utilities", 1)
            ],
            [],
            (sp, descriptor) => ActivatorUtilities.CreateInstance<ToolsPageHost>(sp, descriptor))
    ];

    public IReadOnlyList<MainTabDescriptor> MainTabs { get; } =
    [
        new(
            MainTab.Tools,
            PageIds.Tools,
            "Main.Tab.Tools",
            "lucide/wrench",
            3)
        {
            IsVisible = () => HiddenFeatureState.ForceShow
                || !Config.Preference.Hide.PageTools
        }
    ];
}