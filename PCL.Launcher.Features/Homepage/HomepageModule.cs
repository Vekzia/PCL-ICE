using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Views.Pages.Launch;
using PCL.Views.Pages.Homepage;

namespace PCL.Launcher.Features.Homepage;

public sealed class HomepageModule : ILauncherFeatureModule
{
    public string Id => "homepage";

    public void RegisterServices(IServiceCollection services)
    {
        HomepageFeatures.Hints = new HomepageHintProvider();
        services.AddTransient<PageLaunchRight>();
        HomepageFeatures.CreatePresenter = provider => provider.GetRequiredService<PageLaunchRight>();
    }

    private sealed class HomepageHintProvider : IHomepageHints
    {
        public string GetRandomHint(bool enableLengthLimit = false, bool raw = false) =>
            HomepageHints.GetRandomHint(enableLengthLimit, raw);
    }
}
