using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.GameManage;

/// <summary>Owns the linked game-manage settings page, view model and navigation contribution.</summary>
public sealed class SettingsGameManageModule : ILauncherFeatureModule
{
    public string Id => "settings.game-manage";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupGameManageViewModel>();
        services.AddTransient<PageSetupGameManage>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupGameManage,
            "Setup.Left.Item.GameManage",
            "lucide/book-marked",
            "game",
            2,
            (services, _) => services.GetRequiredService<PageSetupGameManage>(),
            IsVisible: () => !Config.Preference.Hide.SetupGameManage,
            ResetMessageKey: "Setup.Left.Reset.GameManage.Message"));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
