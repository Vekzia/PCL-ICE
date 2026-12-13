using PCL.Navigation;

namespace PCL.Launcher.Contracts;

public sealed class InstanceContext : IInstanceContext
{
    public static InstanceContext Shared { get; } = new();
    public static McInstance? CurrentInstance { get; set; }
    public McInstance? Current => CurrentInstance;
    public event Action? Changed;
    public void Select(McInstance instance) { CurrentInstance = instance; Changed?.Invoke(); }
}

public interface IPreparePageNavigation
{
    void PrepareNavigation(PageParameter? parameter);
}

public interface IReselectablePage
{
    void OnReselected();
}
