using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation.Catalog;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.SettingsUiSupport;

/// <summary>Owns the settings root and navigation UI; omitted when no settings feature is selected.</summary>
public sealed class SettingsUiSupportModule : ILauncherFeatureModule
{
    public string Id => "support.settings-ui";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupLeftViewModel>();
        services.AddTransient<PageSetupLeft>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        var module = new SetupPageModule();
        foreach (var page in module.Pages)
            pages.AddRoot(page, module.MainTabs.FirstOrDefault(tab => tab.DefaultPage == page.Id));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
