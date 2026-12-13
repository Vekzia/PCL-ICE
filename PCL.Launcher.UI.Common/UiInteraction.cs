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
using PCL.Navigation;

namespace PCL.UI;

/// <summary>把业务层 UI 交互落到界面的弹窗、提示与导航服务。</summary>
public static class UiInteraction
{
    public static Window? MainWindow =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
        ?.MainWindow;

    public static void Hint(string text, NotificationType type)
    {
        HintService.Show(
            type switch
            {
                NotificationType.Success => Hints.Success(text),
                NotificationType.Warning => Hints.Warning(text),
                NotificationType.Error => Hints.Error(text),
                _ => Hints.Info(text)
            });
    }

    public static async Task<int> MessageAsync(
        string text,
        string? title,
        string? button1,
        string? button2 = "",
        string? button3 = "",
        bool isWarn = false,
        Action? button1Action = null,
        Action? button2Action = null,
        Action? button3Action = null)
    {
        var request = CreateMessageRequest(
            text,
            title,
            button1,
            button2,
            button3,
            isWarn,
            button1Action,
            button2Action,
            button3Action);
        return (await DialogService.Instance.ShowAsync(request)).Button;
    }

    public static int MessageBlockingOnWorkerThread(
        string text,
        string? title,
        string? button1,
        string? button2 = "",
        string? button3 = "",
        bool isWarn = false,
        Action? button1Action = null,
        Action? button2Action = null,
        Action? button3Action = null)
    {
        var request = CreateMessageRequest(
            text,
            title,
            button1,
            button2,
            button3,
            isWarn,
            button1Action,
            button2Action,
            button3Action);
        return DialogService.Instance.ShowBlockingOnWorkerThread(request).Button;
    }

    public static void MessageNotification(
        string text,
        string? title,
        string? button1,
        string? button2 = "",
        string? button3 = "",
        bool isWarn = false,
        Action? button1Action = null,
        Action? button2Action = null,
        Action? button3Action = null)
    {
        var request = CreateMessageRequest(
            text,
            title,
            button1,
            button2,
            button3,
            isWarn,
            button1Action,
            button2Action,
            button3Action);
        DialogService.Instance.ShowNotification(request);
    }

    private static TextDialogRequest CreateMessageRequest(
        string text,
        string? title,
        string? button1,
        string? button2,
        string? button3,
        bool isWarn,
        Action? button1Action,
        Action? button2Action,
        Action? button3Action)
    {
        var buttons = new List<DialogButton>();
        Add(button1, button1Action);
        Add(button2, button2Action);
        Add(button3, button3Action);

        return new TextDialogRequest
        {
            Title = title ?? "",
            Content = text,
            Buttons = buttons.Count == 0 ? DialogButtons.Ok : DialogButtons.From(buttons.ToArray()),
            IsWarn = isWarn
        };

        void Add(string? buttonText, Action? action)
        {
            if (!string.IsNullOrEmpty(buttonText))
                buttons.Add(DialogButton.Create(buttonText, action));
        }
    }

    public static async Task<string?> InputAsync(
        string title,
        string content = "",
        string defaultValue = "")
    {
        return (await DialogService.Instance.ShowAsync(
            new InputDialogRequest
            {
                Title = title,
                Content = content,
                DefaultValue = defaultValue
            })).InputText;
    }

    public static string? InputBlockingOnWorkerThread(
        string title,
        string content = "",
        string defaultValue = "")
    {
        return DialogService.Instance.ShowBlockingOnWorkerThread(
                new InputDialogRequest
                {
                    Title = title,
                    Content = content,
                    DefaultValue = defaultValue
                })
            .InputText;
    }

    public static async Task<int?> SelectAsync(string title, IReadOnlyList<string> options)
    {
        return (await DialogService.Instance.ShowAsync(
            new SelectDialogRequest
            {
                Title = title,
                Options = CreateOptions(options)
            })).SelectedIndex;
    }

    public static int? SelectBlockingOnWorkerThread(string title, IReadOnlyList<string> options)
    {
        return DialogService.Instance.ShowBlockingOnWorkerThread(
                new SelectDialogRequest
                {
                    Title = title,
                    Options = CreateOptions(options)
                })
            .SelectedIndex;
    }

    public static async Task<IReadOnlyList<int>?> MultiSelectAsync(
        string title,
        IReadOnlyList<string> options)
    {
        var result = await DialogService.Instance.ShowAsync(
            new SelectDialogRequest
            {
                Title = title,
                Options = CreateOptions(options),
                MultiSelect = true
            });
        return result.SelectedIndices;
    }

    public static IReadOnlyList<int>? MultiSelectBlockingOnWorkerThread(
        string title,
        IReadOnlyList<string> options)
    {
        return DialogService.Instance.ShowBlockingOnWorkerThread(
                new SelectDialogRequest
                {
                    Title = title,
                    Options = CreateOptions(options),
                    MultiSelect = true
                })
            .SelectedIndices;
    }

    private static DialogOption[] CreateOptions(IReadOnlyList<string> options)
    {
        return
        [
            .. options.Select(option => new DialogOption
            {
                Text = option
            })
        ];
    }

    public static void OpenWebsite(string url)
    {
        try
        {
            Process.Start(
                new ProcessStartInfo(url)
                {
                    UseShellExecute = true
                });
        }
        catch (Exception ex)
        {
            LogWrapper.Warn(ex, "UI", $"打开网页失败：{url}");
        }
    }

    public static void Shutdown()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime
            desktop)
            desktop.Shutdown();
    }

    /// <summary>更新完成后重启：交给生命周期在服务停止（含单实例锁释放）后以相同参数重新拉起当前可执行文件。</summary>
    public static void Restart()
    {
        try
        {
            Lifecycle.RequestRestartOnExit(_GetRestartArguments());
        }
        catch (Exception ex)
        {
            LogWrapper.Error(ex, "UI", "更新后重启请求失败，无法自动重启，请手动重新启动启动器");
            throw;
        }

        Shutdown();
    }

    private static string? _GetRestartArguments()
    {
        var arguments = Environment.GetCommandLineArgs();
        if (arguments.Length <= 1) return null;
        return string.Join(
            ' ',
            arguments
                .Skip(1)
                .Select(static argument =>
                    argument.Length == 0
                    || argument.Any(char.IsWhiteSpace)
                    || argument.Contains('"')
                        ? "\"" + argument.Replace("\"", "\\\"") + "\""
                        : argument));
    }

    /// <summary>把动作调度到 UI 线程；界面尚未就绪时直接执行，由动作自身处理空窗口。</summary>
    public static void RunOnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    public static void WarnMissing(string feature, string todoId)
    {
        LogWrapper.Warn(
            "UI",
            $"UI {feature} 的界面宿主尚未接入（{todoId}），本次调用已跳过；需要页面/壳登记对应 页面/壳契约 接口");
    }

    public static void NotImplemented(string feature, string todoId)
    {
        LogWrapper.Warn(
            "UI",
            $"UI {feature} 尚未实现（TODO({todoId})），本次调用已忽略");
    }

    public static bool TryShellAction(
        string feature,
        string todoId,
        Action<IQuickActionPanel> action)
    {
        var shell = QuickActionPanel.Current;
        if (shell is not null)
        {
            RunOnUi(() => action(shell));
            return true;
        }

        WarnMissing(feature, todoId);
        return false;
    }

    public static void RefreshDownloadButton(string feature)
    {
        var panel = QuickActionPanel.Current;
        if (panel is not null)
        {
            RunOnUi(panel.RefreshDownloadButton);
            return;
        }

        WarnMissing(feature, "SHELL");
    }
}

/// <summary>业务层与用户的交互：提示、消息框、确认与打开网页。</summary>
public sealed class UserInteractionBridge : IUserInteraction
{
    public void ShowHint(string text, NotificationType type = NotificationType.Info)
    {
        UiInteraction.Hint(text, type);
    }

    public void ShowMessageBox(
        string text,
        string? title = null,
        string? button1 = null,
        bool isWarn = false)
    {
        UiInteraction.MessageNotification(text, title, button1, isWarn: isWarn);
    }

    public void OpenWebsite(string url)
    {
        UiInteraction.OpenWebsite(url);
    }

    public bool ShowConfirm(
        string text,
        string? title = null,
        string? confirmText = null,
        string? cancelText = null)
    {
        return UiInteraction.MessageBlockingOnWorkerThread(
                text,
                title,
                confirmText ?? Lang.Text("Common.Action.Confirm"),
                cancelText ?? Lang.Text("Common.Action.Cancel"))
            == 1;
    }
}

/// <summary>更新流程的通知桥接：更新页导航、重启按钮、下载按钮与设置页按钮都接到真实界面。</summary>
public sealed class UpdateUiBridge : IUpdateUi
{
    public int ShowMessageBox(
        string caption,
        string? title = null,
        string? button1 = null,
        string? button2 = "",
        string? button3 = "",
        bool isWarn = false,
        Action? button1Action = null,
        Action? button2Action = null,
        Action? button3Action = null)
    {
        return UiInteraction.MessageBlockingOnWorkerThread(
            caption,
            title,
            button1,
            button2,
            button3,
            isWarn,
            button1Action,
            button2Action,
            button3Action);
    }

    public void ShowHint(string text, NotificationType type = NotificationType.Info)
    {
        UiInteraction.Hint(text, type);
    }

    public void NavigateSetupUpdate()
    {
        if (PageCatalog.FindSubPage(PageIds.Setup, SubPageIds.SetupUpdate) is not null)
            PageRouter.Navigate(PageIds.Setup, SubPageIds.SetupUpdate);
    }

    public void ShowUpdateRestartButton(string tooltipKey, params object?[] args)
    {
        UiInteraction.TryShellAction(
            nameof(ShowUpdateRestartButton),
            "SHELL",
            shell => shell.ShowUpdateRestartButton(tooltipKey, args));
    }

    public void RefreshDownloadButton()
    {
        UiInteraction.RefreshDownloadButton(nameof(RefreshDownloadButton));
    }

    public void UpdateSetupButton(string textKey, bool enabled, params object?[] args)
    {
        var presenter = PCL.Launcher.Contracts.FeaturePresenters.UpdateSettings;
        if (presenter is null) return;
        UiInteraction.RunOnUi(() => presenter.SetUpdateButton(textKey, enabled, args));
    }

    public void ExitApplication(bool restart)
    {
        if (restart)
        {
            UiInteraction.Restart();
            return;
        }

        UiInteraction.Shutdown();
    }
}

/// <summary>公告按钮动作桥接：把公告里的命令交给自定义事件分发。</summary>
public sealed class AnnouncementActionsBridge : IAnnouncementActionHandler
{
    public void Execute(string command, string? parameter)
    {
        // The string entry point is retained for ABI compatibility, with a narrow typed mapping.
        if (command == "OpenUrl" && parameter is not null)
            Execute(new PCL.Core.App.Branding.IceAnnouncementAction
            { Kind = PCL.Core.App.Branding.IceAnnouncementActionKind.OpenUrl, Target = parameter });
    }

    public void Execute(PCL.Core.App.Branding.IceAnnouncementAction action)
    {
        if (!action.IsValid) return;
        if (action.Kind == PCL.Core.App.Branding.IceAnnouncementActionKind.OpenUrl)
        {
            UiInteraction.RunOnUi(() => Basics.OpenPath(action.Target));
            return;
        }
        var navigator = ApplicationRuntime.GetService<PCL.Core.App.Branding.IIceFeatureNavigator>();
        if (navigator?.IsAvailable(action.Target) == true)
            UiInteraction.RunOnUi(() => navigator.TryOpen(action.Target));
        else
            UiInteraction.RunOnUi(() => LauncherUi.Interaction?.ShowHint(Lang.Text("Ice.Announcement.ActionUnavailable")));
    }
}


public interface IQuickActionPanel
{
    void ShowUpdateRestartButton(string tooltipKey, params object?[] args);
    void RefreshDownloadButton();
    void RefreshBackButton();
    void RefreshAllStates();
}
public static class QuickActionPanel
{
    public static IQuickActionPanel? Current { get; private set; }
    public static void Attach(IQuickActionPanel panel) => Current = panel;
}
