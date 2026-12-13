using Microsoft.Extensions.DependencyInjection;
using PCL.Views.Pages.Instance;
using PCL.Views.Pages.Select;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Navigation.Catalog;

public sealed class InstancePageModule : IPageModule
{
    public IReadOnlyList<PageDescriptor> Pages { get; } =
    [
        new(
            PageIds.InstanceSelect,
            "Main.Title.InstanceSelect",
            null,
            null,
            300d,
            null,
            [],
            [],
            (sp, _) => ActivatorUtilities.CreateInstance<InstanceSelectHost>(sp)),
        new(
            PageIds.InstanceSetup,
            "Main.Title.InstanceSetup",
            null,
            null,
            210d,
            SubPageIds.VersionOverall,
            [
                new PageGroupDescriptor("game", "Instance.Left.Game", 0),
                new PageGroupDescriptor("resources", "Instance.Left.Resources", 1)
            ],
            [],
            (sp, descriptor) =>
                ActivatorUtilities.CreateInstance<InstanceSetupHost>(sp, descriptor))
    ];
}
