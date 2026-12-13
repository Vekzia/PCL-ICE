namespace PCL.Views.Shell;

/// <summary>页面可实现的壳级快捷键扩展，由主窗口在按键时调用。</summary>
public interface IShellShortcutTarget
{
    bool ToggleHiddenInstances();

    bool LaunchGame();
}

/// <summary>功能隐藏（F12）的运行时开关，设置页读取该状态决定隐藏项是否显示。</summary>
public static class HiddenFeatureState
{
    public static bool ForceShow { get; private set; }

    public static event Action? Changed;

    public static void Toggle()
    {
        ForceShow = !ForceShow;
        Changed?.Invoke();
    }

    public static void Notify()
    {
        Changed?.Invoke();
    }
}
