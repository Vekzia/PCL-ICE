using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages;
using PCL.Views.Pages.Help;

namespace PCL.Launcher.Features.Help;

public sealed class HelpModule : ILauncherFeatureModule
{
    public string Id => "help";

    public void RegisterServices(IServiceCollection services)
    {
        services.AddTransient<PageHelpDetail>();
        services.AddTransient<HelpDetailHost>();
        HelpFeatures.Current = new HelpActions();
    }

    public void ContributePages(IPageContributionRegistry pages) => pages.AddRoot(new PageDescriptor(
        PageIds.HelpDetail, "", null, null, 0d, null, [], [],
        (provider, _) => provider.GetRequiredService<HelpDetailHost>()));

    private sealed class HelpActions : IHelpActions
    {
        public void Open(string location)
        {
            var title = PageHelpDetail.ReadTitle(location);
            LauncherCommon.RunInUiWait(() => PageRouter.Navigate(new PageRoute(
                PageIds.HelpDetail, null, location, string.IsNullOrEmpty(title) ? null : title)));
        }
    }
}
