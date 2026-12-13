using PCL.Core.App;
using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Tools;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Tools.Utilities;

/// <summary>Registers the independently installed tools.utilities feature.</summary>
public sealed class ToolsUtilitiesModule : ILauncherFeatureModule
{
    public string Id => "tools.utilities";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton<IUtilityActions, UtilityActions>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(Sub(
            PageIds.Tools,
            SubPageIds.ToolsTest,
            "Tools.Left.Utilities.Title",
            "lucide/tool-case",
            "utilities",
            1,
            (sp, _) => ActivatorUtilities.CreateInstance<PageToolsTest>(sp),
            () => !Config.Preference.Hide.ToolsTest));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}

internal sealed class UtilityActions : IUtilityActions
{
    public void ShowDailyFortune() => PageToolsTest.ShowDailyFortune();
    public void ClearTrash() => PageToolsTest.ClearTrash();
    public Task StartCustomDownloadAsync(string url, string? fileName, string savePath) => PageToolsTest.StartCustomDownloadAsync(url, fileName, savePath);
}
