using System.Reflection;
using PCL.Core.App.IoC;

namespace PCL.Launcher.Contracts;

public sealed class FeatureLifecycleRegistry : IFeatureLifecycleRegistry
{
    public void RegisterServiceTypes(params Type[] serviceTypes)
    {
        foreach (var group in serviceTypes.Select(type => (Type: type, Attribute: type.GetCustomAttribute<LifecycleServiceAttribute>()))
            .GroupBy(item => item.Attribute?.StartState ?? throw new InvalidOperationException($"Missing lifecycle state: {item.Type.FullName}")))
            Lifecycle.RegisterServiceTypes(group.Key, group.OrderByDescending(item => item.Attribute!.Priority).Select(item => item.Type).ToArray());
    }
}
