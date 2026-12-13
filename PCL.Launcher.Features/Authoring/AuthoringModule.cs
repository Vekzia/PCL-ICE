using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;

namespace PCL.Launcher.Features.Authoring;

public sealed class AuthoringModule : ILauncherFeatureModule
{
    public string Id => "authoring";
    public void RegisterServices(IServiceCollection services) => services.AddTransient<PageAuthoring>();
    public void ContributePages(IPageContributionRegistry pages) => pages.AddSubPage(new SubPageDescriptor(
        new SubPageId(PageIds.Setup, "SetupAuthoring"), "Authoring.Title", "lucide/package-open", "launcher", 50,
        (services, _) => services.GetRequiredService<PageAuthoring>()));
}
