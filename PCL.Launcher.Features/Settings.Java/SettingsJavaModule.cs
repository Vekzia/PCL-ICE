using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.Java;

/// <summary>Owns the linked java settings page, view model and navigation contribution.</summary>
public sealed class SettingsJavaModule : ILauncherFeatureModule
{
    public string Id => "settings.java";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupJavaViewModel>();
        services.AddTransient<PageSetupJava>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupJava,
            "Setup.Left.Item.Java",
            "lucide/coffee",
            "game",
            1,
            (services, _) => services.GetRequiredService<PageSetupJava>(),
            IsVisible: () => !Config.Preference.Hide.SetupJava,
            CanRefresh: true));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
