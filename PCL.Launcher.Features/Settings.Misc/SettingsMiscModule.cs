using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.Misc;

/// <summary>Owns the linked misc settings page, view model and navigation contribution.</summary>
public sealed class SettingsMiscModule : ILauncherFeatureModule
{
    public string Id => "settings.misc";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupLauncherMiscViewModel>();
        services.AddTransient<PageSetupLauncherMisc>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupLauncherMisc,
            "Setup.Left.Item.Misc",
            "lucide/monitor-cog",
            "launcher",
            6,
            (services, _) => services.GetRequiredService<PageSetupLauncherMisc>(),
            IsVisible: () => !Config.Preference.Hide.SetupLauncherMisc,
            ResetMessageKey: "Setup.Left.Reset.Misc.Message"));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
