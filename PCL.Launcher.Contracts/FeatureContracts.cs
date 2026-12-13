using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using PCL.Navigation;

namespace PCL.Launcher.Contracts;

/// <summary>All contributions are registered before any lifecycle service is started.</summary>
public interface ILauncherFeatureModule
{
    string Id { get; }
    int ApiVersion => FeatureManifest.CurrentApiVersion;
    void RegisterServices(IServiceCollection services) { }
    void ContributePages(IPageContributionRegistry pages) { }
    void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}

public interface IFeatureLifecycleRegistry
{
    void RegisterServiceTypes(params Type[] serviceTypes);
}

public interface IPageContributionRegistry
{
    void AddRoot(PageDescriptor page, MainTabDescriptor? tab = null);
    void AddSubPage(SubPageDescriptor page);
}

public interface IFeatureCapabilities
{
    IReadOnlySet<string> ModuleIds { get; }
    bool IsAvailable(string moduleId);
}

/// <summary>Shell actions used by reusable UI and feature assemblies.</summary>
public interface IShellActions
{
    void RefreshNavigation();
    void RefreshQuickActions();
    event Action? RefreshRequested;
}

public interface IInstanceContext
{
    McInstance? Current { get; }
    void Select(McInstance instance);
    event Action? Changed;
}

public interface IUpdateSettingsPresenter
{
    void SetUpdateButton(string textKey, bool enabled, params object?[] args);
}

/// <summary>Optional features publish presenters without requiring a concrete page reference.</summary>
public static class FeaturePresenters
{
    public static IUpdateSettingsPresenter? UpdateSettings { get; set; }
}

public interface IUtilityActions
{
    void ShowDailyFortune();
    void ClearTrash();
    Task StartCustomDownloadAsync(string url, string? fileName, string savePath);
}
