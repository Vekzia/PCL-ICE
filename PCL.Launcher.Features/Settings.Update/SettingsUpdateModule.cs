using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.Update;

/// <summary>Owns the linked update settings page, view model and navigation contribution.</summary>
public sealed class SettingsUpdateModule : ILauncherFeatureModule
{
    public string Id => "settings.update";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupUpdateViewModel>();
        services.AddTransient<PageSetupUpdate>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupUpdate,
            "Setup.Left.Item.Update",
            "lucide/refresh-cw",
            "about",
            8,
            (services, _) => services.GetRequiredService<PageSetupUpdate>(),
            IsVisible: () => !Config.Preference.Hide.SetupUpdate));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
