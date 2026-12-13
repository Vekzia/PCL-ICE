using System;
using System.Runtime.InteropServices;

namespace PCL.Core.App.Branding;

/// <summary>Runtime package identity supplied by the launcher host, with no dependency on optional modules.</summary>
public static class IceOperationsContext
{
    public static Func<IceReleaseTarget>? TargetResolver { get; set; }

    public static IceReleaseTarget Target
    {
        get
        {
            var target = TargetResolver?.Invoke() ?? new IceReleaseTarget("lite", RuntimeInformation.RuntimeIdentifier, "framework-dependent");
            target.Validate();
            return target;
        }
    }
}
