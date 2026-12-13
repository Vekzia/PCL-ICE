using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.Appearance;

/// <summary>Owns the linked appearance settings page, view model and navigation contribution.</summary>
public sealed class SettingsAppearanceModule : ILauncherFeatureModule
{
    public string Id => "settings.appearance";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupUIViewModel>();
        services.AddTransient<PageSetupUI>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupUi,
            "Setup.Left.Item.Ui",
            "lucide/palette",
            "launcher",
            4,
            (services, _) => services.GetRequiredService<PageSetupUI>(),
            IsVisible: () => !Config.Preference.Hide.SetupUi,
            ResetMessageKey: "Setup.Left.Reset.Ui.Message"));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
