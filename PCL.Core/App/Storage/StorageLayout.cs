using System;
using System.IO;

namespace PCL.Core.App.Storage;

/// <summary>Immutable storage layout, selected once before configuration is opened.</summary>
public sealed class StorageLayout
{
    public static StorageLayout Current => Paths.Layout;
    public string Root { get; }
    public bool IsPortable { get; }
    public string Data { get; }
    public string Shared { get; }
    public string Local { get; }
    public string State { get; }
    public string Temp { get; }
    public string Java => Path.Combine(Root, "Java");
    public string Minecraft => Path.Combine(Root, ".minecraft");
    public string VaultPath => Path.Combine(Shared, "credentials.v1.vault");

    public StorageLayout(string root, bool isPortable = true, string? data = null,
        string? shared = null, string? local = null, string? state = null, string? temp = null)
    {
        if (!Path.IsPathFullyQualified(root)) throw new ArgumentException("Storage root must be absolute.", nameof(root));
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        IsPortable = isPortable;
        Data = data ?? Path.Combine(Root, "Data");
        Shared = shared ?? Path.Combine(Root, "Shared");
        Local = local ?? Path.Combine(Root, "Local");
        State = state ?? Path.Combine(Root, "State");
        Temp = temp ?? Path.Combine(Root, "Temp");
        if (IsPortable)
            foreach (var path in new[] { Data, Shared, Local, State, Temp })
                if (!PortablePathReference.IsWithin(path, Root)) throw new ArgumentException("Portable layout directories must remain inside the storage root.");
    }

    public void CreateDirectories()
    {
        foreach (var path in new[] { Root, Data, Shared, Local, State, Temp }) Directory.CreateDirectory(path);
    }
}
