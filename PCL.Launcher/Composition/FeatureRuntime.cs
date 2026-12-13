using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using PCL.Core.App;
using PCL.Core.App.Branding;
using PCL.Core.App.Configuration;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Navigation.Catalog;
using PCL.UI;

namespace PCL.Composition;

/// <summary>Explicit runtime composition. No assembly discovery or optional static references.</summary>
public static class FeatureRuntime
{
    public static FeatureModuleLoader? Current { get; private set; }

    public static FeatureModuleLoader Register(IServiceCollection services)
    {
        if (Current is not null) throw new InvalidOperationException("Feature runtime already initialized.");
        var assembly = typeof(FeatureRuntime).Assembly;
        var metadata = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
        string Require(string key) => metadata.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value : throw new InvalidDataException($"Missing host build identity: {key}");
        var expected = new FeatureRuntimeIdentity(Require("IceBuildId"), Require("IceRid"), Require("IceRuntimeFlavor"));
        if (expected.Rid != RuntimeInformation.RuntimeIdentifier)
            throw new InvalidDataException("Feature package RID differs from the active runtime.");
        var loader = FeatureModuleLoader.Load(AppContext.BaseDirectory, expected);
        if (loader.Manifest.Preset is { } preset)
            DistributionPreset.ReadAndApply(FeatureModuleLoader.ReadVerifiedFile(loader.Root, preset), Paths.Layout.Root);
        IceOperationsContext.TargetResolver = () => new IceReleaseTarget(
            expected.RuntimeFlavor == "self-contained" ? "full" : "lite", expected.Rid, expected.RuntimeFlavor);
        VaultInteraction.Install();
        var pages = new PageContributionRegistry();
        IPageModule[] shellModules = [new LaunchPageModule(), new DownloadPageModule(), new ToolsPageModule(), new InstancePageModule(), new ShellPageModule()];
        foreach (var module in shellModules)
        foreach (var page in module.Pages)
            pages.AddRoot(page, module.MainTabs.FirstOrDefault(tab => tab.DefaultPage == page.Id),
                page.DefaultSubPage is null && page.SubPages.Count == 0);
        services.AddSingleton(loader);
        services.AddSingleton<IFeatureCapabilities>(loader);
        services.AddSingleton<IIceFeatureNavigator, IceFeatureNavigator>();
        services.AddSingleton<IInstanceContext>(InstanceContext.Shared);
        services.AddSingleton<IShellActions, ShellActions>();
        var lifecycle = new FeatureLifecycleRegistry();
        loader.Register(services, pages, lifecycle);
        PageCatalog.Initialize(pages.Build());
        Current = loader;
        return loader;
    }

    private sealed class ShellActions : IShellActions
    {
        public event Action? RefreshRequested
        {
            add => ShellEvents.RefreshRequested += value;
            remove => ShellEvents.RefreshRequested -= value;
        }
        public void RefreshNavigation() => ShellEvents.RequestRefresh();
        public void RefreshQuickActions() => ShellEvents.RequestQuickActionsRefresh();
    }
}
