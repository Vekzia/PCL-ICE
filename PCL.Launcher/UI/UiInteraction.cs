using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using PCL.Core.App;
using PCL.Core.App.IoC;
using PCL.Core.App.Localization;
using PCL.Core.Logging;
using PCL.Core.Minecraft.Watcher;
using PCL.Core.Platform;
using PCL.Core.UI.Dialogs;
using PCL.Core.UI.Hints;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Launch;
using PCL.Views.Pages.Log;
using PCL.Views.Pages.Setup;
using PCL.Views.Shell;

namespace PCL.UI;

/// <summary>启动流程通知桥接：导航、日志与页面状态都转发到启动页/日志页宿主。</summary>
public sealed class LaunchUiBridge : ILaunchUi
{
    public int ShowMessageBox(
        string text,
        string? title = null,
        string? button1 = null,
        string? button2 = "",
        string? button3 = "",
        bool isWarn = false,
        bool forceWait = false,
        Action? button1Action = null)
    {
        return UiInteraction.MessageBlockingOnWorkerThread(
            text,
            title,
            button1,
            button2,
            button3,
            isWarn,
            button1Action);
    }

    public void SetGpuPreference(string javaExePath, bool preference)
    {
        var service = ApplicationRuntime.Current.Platform.GpuPreference;
        if (!service.IsSupported)
        {
            LogWrapper.Debug("UI", "当前平台不提供 GPU 偏好服务");
            return;
        }

        service.Set(javaExePath, preference);
    }

    public int? ShowSelect(string caption, IReadOnlyList<string> options)
    {
        return UiInteraction.SelectBlockingOnWorkerThread(caption, options);
    }

    public Task<int?> ShowSelectAsync(string caption, IReadOnlyList<string> options)
    {
        return UiInteraction.SelectAsync(caption, options);
    }

    public void OpenExplorer(string path)
    {
        Basics.OpenPath(path);
    }

    public void PrepareLaunchNavigation()
    {
        PageRouter.Navigate(PageIds.Launch);
    }

    public void RefreshLaunchButtons()
    {
        if (PageLaunchLeft.Current is { } page)
        {
            UiInteraction.RunOnUi(page.RefreshLaunchButtons);
            return;
        }

        UiInteraction.WarnMissing(nameof(RefreshLaunchButtons), "LAUNCH");
    }

    public void RefreshLaunchPage(bool show)
    {
        if (PageLaunchLeft.Current is { } page)
        {
            UiInteraction.RunOnUi(() => page.RefreshLaunchPage(show));
            return;
        }

        UiInteraction.WarnMissing(nameof(RefreshLaunchPage), "LAUNCH");
    }

    public void AppendLaunchLog(string text)
    {
        LogWrapper.Info("Launch", text);
        if (HomepageFeatures.LaunchLog is { } sink)
        {
            UiInteraction.RunOnUi(() => sink.AppendLaunchLog(text));
            return;
        }

        UiInteraction.WarnMissing(nameof(AppendLaunchLog), "LAUNCH");
    }

    public void ClearLaunchLog()
    {
        if (HomepageFeatures.LaunchLog is { } sink)
        {
            UiInteraction.RunOnUi(sink.ClearLaunchLog);
            return;
        }

        UiInteraction.WarnMissing(nameof(ClearLaunchLog), "LAUNCH");
    }

    public void ShowLoginPage()
    {
        if (PageLaunchLeft.Current is { } page)
        {
            UiInteraction.RunOnUi(page.ShowLogin);
            return;
        }

        UiInteraction.WarnMissing(nameof(ShowLoginPage), "LAUNCH");
    }

    public void ShowLaunchingPage()
    {
        if (PageLaunchLeft.Current is { } page)
        {
            UiInteraction.RunOnUi(page.ShowLaunching);
            return;
        }

        UiInteraction.WarnMissing(nameof(ShowLaunchingPage), "LAUNCH");
    }

    public void RefreshLaunching()
    {
        if (PageLaunchLeft.Current is { } page)
        {
            UiInteraction.RunOnUi(page.RefreshLaunching);
            return;
        }

        UiInteraction.WarnMissing(nameof(RefreshLaunching), "LAUNCH");
    }

    public void AttachLogPage(GameSession session)
    {
        // 导航与页面创建必须同处 UI 线程；PageLogLeft.Current 在宿主创建左页时同步赋值。
        UiInteraction.RunOnUi(() =>
        {
            PageRouter.Navigate(PageIds.GameLog);
            if (PageLogLeft.Current is { } sink)
            {
                sink.AttachSession(session);
                return;
            }

            UiInteraction.WarnMissing(nameof(AttachLogPage), "LOG");
        });
    }

    public void SetMainWindowState(LaunchWindowState state)
    {
        if (state == LaunchWindowState.Exit)
        {
            UiInteraction.Shutdown();
            return;
        }

        var window = UiInteraction.MainWindow;
        if (window is null) return;
        if (state == LaunchWindowState.Hide) window.Hide();
        else window.WindowState = WindowState.Minimized;
    }

    public (double Width, double Height) GetMainPanSize()
    {
        var window = UiInteraction.MainWindow;
        return window is null ? (0, 0) : (window.Bounds.Width, window.Bounds.Height);
    }
}

/// <summary>Comp 业务的选择/输入弹窗与下载按钮桥接。</summary>
public sealed class CompUiBridge : ICompUi
{
    public int? ShowSelect(
        string caption,
        string? title,
        IReadOnlyList<string> options,
        string? confirmText = null,
        string? cancelText = null)
    {
        return UiInteraction.SelectBlockingOnWorkerThread(title ?? caption, options);
    }

    public List<int>? ShowMultiSelect(
        string caption,
        string? title,
        IReadOnlyList<string> options,
        string? confirmText = null,
        string? cancelText = null)
    {
        return UiInteraction.MultiSelectBlockingOnWorkerThread(title ?? caption, options)?.ToList();
    }

    public string? ShowInput(string title, string text = "", string defaultInput = "")
    {
        return UiInteraction.InputBlockingOnWorkerThread(title, text, defaultInput);
    }

    public void RefreshDownloadButton()
    {
        UiInteraction.RefreshDownloadButton(nameof(RefreshDownloadButton));
    }

    public void LoaderStateChangedHintOnly(Loading.LoaderBase loader)
    {
        switch (loader.State)
        {
            case LoadState.Finished:
                UiInteraction.Hint(
                    $"{loader.DisplayName}{Lang.Text("Common.Status.Success")}",
                    NotificationType.Success);
                break;
            case LoadState.Failed:
                UiInteraction.Hint(
                    $"{loader.DisplayName}{Lang.Text("Common.Status.Failure")}{loader.Error?.Message}",
                    NotificationType.Error);
                break;
            case LoadState.Aborted:
                UiInteraction.Hint(
                    $"{loader.DisplayName}{Lang.Text("Common.Status.Cancelled")}",
                    NotificationType.Info);
                break;
            case LoadState.Waiting:
            case LoadState.Loading:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(loader));
        }
    }

    public int ShowDialog(
        string caption,
        string? title,
        string? button1,
        string? button2 = "",
        string? button3 = "",
        bool isWarn = false)
    {
        return UiInteraction.MessageBlockingOnWorkerThread(
            caption,
            title,
            button1,
            button2,
            button3,
            isWarn);
    }

    public Task<int> ShowDialogAsync(
        string caption,
        string? title,
        string? button1,
        string? button2 = "",
        string? button3 = "",
        bool isWarn = false)
    {
        return UiInteraction.MessageAsync(caption, title, button1, button2, button3, isWarn);
    }
}