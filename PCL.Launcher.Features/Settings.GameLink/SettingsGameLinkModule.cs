using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.GameLink;

/// <summary>Owns the linked game-link settings page, view model and navigation contribution.</summary>
public sealed class SettingsGameLinkModule : ILauncherFeatureModule
{
    public string Id => "settings.game-link";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupGameLinkViewModel>();
        services.AddTransient<PageSetupGameLink>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupGameLink,
            "Setup.Left.Item.GameLink",
            "lucide/bubbles",
            "tools",
            3,
            (services, _) => services.GetRequiredService<PageSetupGameLink>(),
            IsVisible: () => !Config.Preference.Hide.SetupGameLink,
            ResetMessageKey: "Setup.Left.Reset.GameLink.Message"));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
