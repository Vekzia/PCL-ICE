using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Views.Pages.Download;
using PCL.Views.Shell;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Navigation.Catalog;

public sealed class DownloadPageModule : IPageModule
{
    public IReadOnlyList<PageDescriptor> Pages { get; } =
    [
        new(
            PageIds.Download,
            "Download.Left.CommunityResources",
            "lucide/download",
            MainTab.Download,
            210d,
            SubPageIds.DownloadInstall,
            [
                new PageGroupDescriptor("minecraft", "", 0),
                new PageGroupDescriptor("community", "Download.Left.CommunityResources", 1),
                new PageGroupDescriptor("install", "Download.Left.Installation", 2)
            ],
            [],
            (sp, descriptor) => ActivatorUtilities.CreateInstance<PageDownloadHost>(sp, descriptor))
    ];

    public IReadOnlyList<MainTabDescriptor> MainTabs { get; } =
    [
        new(
            MainTab.Download,
            PageIds.Download,
            "Main.Tab.Download",
            "lucide/download",
            1,
            0.9d)
        {
            IsVisible = () => HiddenFeatureState.ForceShow
                || !Config.Preference.Hide.PageDownload
        }
    ];
}