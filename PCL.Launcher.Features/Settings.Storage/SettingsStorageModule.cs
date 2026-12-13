using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.Storage;

/// <summary>Owns the linked storage settings page, view model and navigation contribution.</summary>
public sealed class SettingsStorageModule : ILauncherFeatureModule
{
    public string Id => "settings.storage";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupStorage>();
        PageSetupStorage.InstallInteraction();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            new SubPageId(PageIds.Setup, "SetupStorage"),
            "Setup.Storage.Title",
            "lucide/database",
            "launcher",
            7,
            (services, _) => services.GetRequiredService<PageSetupStorage>()));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
