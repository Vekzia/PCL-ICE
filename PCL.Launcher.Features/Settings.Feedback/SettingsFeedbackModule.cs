using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Setup;

namespace PCL.Launcher.Features.Settings.Feedback;

/// <summary>Owns the optional feedback settings page and its view model.</summary>
public sealed class SettingsFeedbackModule : ILauncherFeatureModule
{
    public string Id => "settings.feedback";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageSetupFeedbackViewModel>();
        services.AddTransient<PageSetupFeedback>();
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(new SubPageDescriptor(
            SubPageIds.SetupFeedback,
            "Setup.Left.Item.Feedback",
            "lucide/message-circle",
            "about",
            9,
            (services, _) => services.GetRequiredService<PageSetupFeedback>(),
            IsVisible: () => !Config.Preference.Hide.SetupFeedback,
            CanRefresh: true));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
