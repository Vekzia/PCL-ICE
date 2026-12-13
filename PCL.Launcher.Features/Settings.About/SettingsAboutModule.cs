using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.About;

/// <summary>Owns the optional about settings page and its view model.</summary>
public sealed class SettingsAboutModule : ILauncherFeatureModule
{
    public string Id => "settings.about";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupAboutViewModel>();
        services.AddTransient<PageSetupAbout>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupAbout,
            "Setup.Left.Item.About",
            "lucide/info",
            "about",
            7,
            (services, _) => services.GetRequiredService<PageSetupAbout>(),
            IsVisible: () => !Config.Preference.Hide.SetupAbout));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
