using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.Launch;

/// <summary>Owns the linked launch settings page, view model and navigation contribution.</summary>
public sealed class SettingsLaunchModule : ILauncherFeatureModule
{
    public string Id => "settings.launch";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupLaunchViewModel>();
        services.AddTransient<PageSetupLaunch>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupLaunch,
            "Setup.Left.Item.Launch",
            "lucide/rocket",
            "game",
            0,
            (services, _) => services.GetRequiredService<PageSetupLaunch>(),
            IsVisible: () => !Config.Preference.Hide.SetupLaunch,
            ResetMessageKey: "Setup.Left.Reset.Launch.Message"));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
