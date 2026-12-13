using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.Log;

/// <summary>Owns the optional log settings page and its view model.</summary>
public sealed class SettingsLogModule : ILauncherFeatureModule
{
    public string Id => "settings.log";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupLogViewModel>();
        services.AddTransient<PageSetupLog>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupLog,
            "Setup.Left.Item.Log",
            "lucide/scroll-text",
            "about",
            10,
            (services, _) => services.GetRequiredService<PageSetupLog>(),
            IsVisible: () => !Config.Preference.Hide.SetupLog));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
