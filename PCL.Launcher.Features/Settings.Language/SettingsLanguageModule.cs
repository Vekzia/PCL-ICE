using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.Language;

/// <summary>Owns the linked language settings page, view model and navigation contribution.</summary>
public sealed class SettingsLanguageModule : ILauncherFeatureModule
{
    public string Id => "settings.language";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupLauncherLanguageViewModel>();
        services.AddTransient<PageSetupLauncherLanguage>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupLauncherLanguage,
            "Setup.Language.Title",
            "lucide/earth",
            "launcher",
            5,
            (services, _) => services.GetRequiredService<PageSetupLauncherLanguage>(),
            IsVisible: () => !Config.Preference.Hide.SetupLauncherLanguage,
            ResetMessageKey: "Setup.Left.Reset.Language.Message"));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
