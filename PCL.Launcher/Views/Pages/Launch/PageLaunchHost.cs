using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.UI.Controls;

namespace PCL.Views.Pages.Launch;

/// <summary>The launch shell has no dependency on the optional homepage implementation.</summary>
public sealed class PageLaunchHost : IPageHost
{
    private readonly PageLaunchLeft _left;
    private readonly Control _right;

    public PageLaunchHost(PageLaunchLeft left, IServiceProvider services)
    {
        _left = left;
        var homepage = HomepageFeatures.CreatePresenter?.Invoke(services);
        if (homepage is not null)
        {
            _right = homepage.View;
            HomepageFeatures.LaunchLog = homepage;
        }
        else
        {
            var placeholder = new LaunchRightPlaceholder();
            _right = placeholder;
            HomepageFeatures.LaunchLog = placeholder;
        }
    }

    public PageId Page => PageIds.Launch;
    public MainTab? Tab => MainTab.Launch;
    public double LeftWidth => 300d;
    public string GetTitle(PageRoute stack) => string.Empty;
    public Control? GetLeft(PageRoute stack) => _left;
    public Control GetRight(PageRoute stack) => _right;

    /// <summary>Small host-only fallback: blank by default, with a debug launch log.</summary>
    private sealed class LaunchRightPlaceholder : MyPageRight, ILaunchLogPresenter
    {
        private readonly TextBlock _log = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20) };
        private readonly Border _container;

        public LaunchRightPlaceholder()
        {
            _container = new Border { Child = _log, Margin = new Thickness(25), IsVisible = LauncherCommon.ModeDebug };
            _container.Classes.Add("Card");
            var scroll = new MyScrollViewer { Content = _container };
            Child = scroll;
            PanScroll = scroll;
            Loaded += (_, _) =>
            {
                LauncherCommon.ModeDebugChanged -= OnModeDebugChanged;
                LauncherCommon.ModeDebugChanged += OnModeDebugChanged;
                OnModeDebugChanged(LauncherCommon.ModeDebug);
            };
            Unloaded += (_, _) => LauncherCommon.ModeDebugChanged -= OnModeDebugChanged;
        }

        private void OnModeDebugChanged(bool enabled) => RunOnUi(() => _container.IsVisible = enabled);
        public void AppendLaunchLog(string text) => RunOnUi(() => _log.Text += text);
        public void ClearLaunchLog() => RunOnUi(() => _log.Text = string.Empty);
        private static void RunOnUi(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess()) action();
            else Dispatcher.UIThread.Post(action);
        }
    }
}
