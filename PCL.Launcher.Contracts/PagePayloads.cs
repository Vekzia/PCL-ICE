namespace PCL.Navigation;

/// <summary>Help payload independent of the optional help renderer.</summary>
public sealed record HelpContent(string SourcePath, string Title, string Xaml);

public sealed record CompDetailParameter(
    Comp.CompProject Project,
    Comp.CompType TargetType,
    string? TargetGameVersion,
    Comp.CompLoaderType TargetModLoader);

public sealed record CompSearchContext(string? TargetGameVersion, Comp.CompLoaderType TargetModLoader);

public static class ResourceSaveFolders
{
    public static Dictionary<Comp.CompType, string> CachedFolder { get; } = [];
    public static void SetCachedFolder(Comp.CompType type, string? folder)
    {
        if (!string.IsNullOrWhiteSpace(folder)) CachedFolder[type] = folder;
    }
}
