using Avalonia.Controls;

namespace PCL.Launcher.Contracts;

/// <summary>Optional homepage surface. The launch host owns the empty fallback.</summary>
public interface IHomepagePresenter : ILaunchLogPresenter
{
    Control View { get; }
    void Refresh();
}

public interface ILaunchLogPresenter
{
    void AppendLaunchLog(string text);
    void ClearLaunchLog();
}

public interface IHomepageHints
{
    string GetRandomHint(bool enableLengthLimit = false, bool raw = false);
}

public interface IHelpActions
{
    void Open(string location);
}

/// <summary>Typed optional UI entry points; no feature assembly is referenced by the host.</summary>
public static class HomepageFeatures
{
    public static Func<IServiceProvider, IHomepagePresenter>? CreatePresenter { get; set; }
    public static IHomepageHints? Hints { get; set; }
    public static ILaunchLogPresenter? LaunchLog { get; set; }
}

public static class HelpFeatures
{
    public static IHelpActions? Current { get; set; }
}
