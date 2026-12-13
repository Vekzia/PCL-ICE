namespace PCL.Launcher.Contracts;

/// <summary>Events published by the shell and consumed only by installed features.</summary>
public static class ShellEvents
{
    public static Func<bool>? IsInstanceSelectionShowingHidden { get; set; }
    public static event Action<string>? AuthServerProfileRequested;
    public static void RequestAuthServerProfile(string server) => AuthServerProfileRequested?.Invoke(server);
    public static event Action? RefreshRequested;
    public static event Action? QuickActionsRefreshRequested;
    public static event Action? SettingsVisibilityChanged;
    public static void RequestRefresh() => RefreshRequested?.Invoke();
    public static void RequestQuickActionsRefresh() => QuickActionsRefreshRequested?.Invoke();
    public static void NotifySettingsVisibilityChanged() => SettingsVisibilityChanged?.Invoke();
}
