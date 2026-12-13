using PCL.Core.App.Branding;
using PCL.Launcher.Contracts;
using PCL.Navigation;

namespace PCL.UI;

/// <summary>Resolves Ice announcement targets only to features present in the installed manifest and catalog.</summary>
public sealed class IceFeatureNavigator(IFeatureCapabilities capabilities) : IIceFeatureNavigator
{
    private static readonly IReadOnlyDictionary<string, SubPageId> Routes = new Dictionary<string, SubPageId>(StringComparer.Ordinal)
    {
        ["authoring"] = SubPageIds.SetupAuthoring,
        ["settings.launch"] = SubPageIds.SetupLaunch,
        ["settings.java"] = SubPageIds.SetupJava,
        ["settings.game-manage"] = SubPageIds.SetupGameManage,
        ["settings.game-link"] = SubPageIds.SetupGameLink,
        ["settings.appearance"] = SubPageIds.SetupUi,
        ["settings.language"] = SubPageIds.SetupLauncherLanguage,
        ["settings.misc"] = SubPageIds.SetupLauncherMisc,
        ["settings.update"] = SubPageIds.SetupUpdate,
        ["settings.storage"] = new(PageIds.Setup, "SetupStorage"),
        ["settings.about"] = SubPageIds.SetupAbout,
        ["settings.feedback"] = SubPageIds.SetupFeedback,
        ["settings.log"] = SubPageIds.SetupLog,
        ["download.versions"] = SubPageIds.DownloadInstall,
        ["download.resources"] = SubPageIds.DownloadMod,
        ["tools.utilities"] = SubPageIds.ToolsTest,
        ["tools.link"] = SubPageIds.ToolsGameLink,
        ["instance.settings"] = SubPageIds.VersionSetup,
        ["instance.install"] = SubPageIds.VersionInstall,
        ["instance.export"] = SubPageIds.VersionExport,
        ["instance.resources"] = SubPageIds.VersionMod,
        ["instance.saves"] = SubPageIds.VersionWorld,
        ["instance.screenshots"] = SubPageIds.VersionScreenshot,
        ["instance.servers"] = SubPageIds.VersionServer
    };

    public bool IsAvailable(string featureId)
    {
        if (!capabilities.IsAvailable(featureId)) return false;
        if (featureId == "homepage") return PageCatalog.GetPage(PageIds.Launch) is not null;
        if (featureId == "help") return HelpFeatures.Current is not null && PageCatalog.GetPage(PageIds.HelpDetail) is not null;
        return Routes.TryGetValue(featureId, out var route) && PageCatalog.FindSubPage(route.Parent, route) is not null
            && (route.Parent != PageIds.InstanceSetup || InstanceContext.Shared.Current is not null);
    }

    public bool TryOpen(string featureId)
    {
        if (!IsAvailable(featureId)) return false;
        if (featureId == "homepage") { PageRouter.Navigate(PageIds.Launch); return true; }
        if (featureId == "help") { HelpFeatures.Current!.Open(EndpointCatalog.Current.Help.AbsoluteUri); return true; }
        var route = Routes[featureId];
        PageParameter? parameter = null;
        if (route.Parent == PageIds.InstanceSetup && InstanceContext.Shared.Current is { } instance) parameter = instance;
        PageRouter.Navigate(route.Parent, route, parameter);
        return true;
    }
}
