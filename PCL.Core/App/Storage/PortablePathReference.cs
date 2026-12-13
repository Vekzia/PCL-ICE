using System;
using System.IO;

namespace PCL.Core.App.Storage;

/// <summary>Root-relative references survive moving IceData. External references remain explicitly absolute.</summary>
public static class PortablePathReference
{
    public const string RelativePrefix = "root:";
    public const string ExternalPrefix = "external:";
    public static string Encode(string path) => Encode(path, StorageLayout.Current.Root);
    public static string Resolve(string reference) => Resolve(reference, StorageLayout.Current.Root);
    public static string Encode(string path, string root)
    {
        root = NormalizeRoot(root);
        var absolute = Path.GetFullPath(path, root);
        return IsWithin(absolute, root)
            ? RelativePrefix + Path.GetRelativePath(root, absolute).Replace('\\', '/')
            : ExternalPrefix + absolute;
    }
    public static string Resolve(string reference, string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        root = NormalizeRoot(root);
        if (reference.StartsWith(ExternalPrefix, StringComparison.Ordinal))
        {
            var external = reference[ExternalPrefix.Length..];
            if (!Path.IsPathFullyQualified(external)) throw new ArgumentException("External reference must be absolute.", nameof(reference));
            return Path.GetFullPath(external);
        }
        var taggedRelative = reference.StartsWith(RelativePrefix, StringComparison.Ordinal);
        var relative = taggedRelative ? reference[RelativePrefix.Length..] : reference;
        if (Path.IsPathFullyQualified(relative) && !taggedRelative) return Path.GetFullPath(relative); // Legacy absolute references.
        if (Path.IsPathRooted(relative) || relative.Contains(':')) throw new ArgumentException("Invalid relative reference.", nameof(reference));
        relative = relative.Replace('\\', '/');
        foreach (var segment in relative.Split('/'))
            if (segment == "..") throw new ArgumentException("Parent traversal is not a path reference.", nameof(reference));
        var resolved = Path.GetFullPath(relative.Replace('/', Path.DirectorySeparatorChar), root);
        if (!IsWithin(resolved, root)) throw new ArgumentException("Path reference escaped the storage root.", nameof(reference));
        var cursor = root;
        foreach (var segment in Path.GetRelativePath(root, resolved).Split(Path.DirectorySeparatorChar))
        {
            cursor = Path.Combine(cursor, segment);
            if ((File.Exists(cursor) || Directory.Exists(cursor)) && (File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Root references do not follow symbolic links.", nameof(reference));
        }
        return resolved;
    }
    public static bool IsWithin(string path, string root)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        root = NormalizeRoot(root);
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path, root));
        return string.Equals(path, root, comparison) || path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, comparison);
    }
    private static string NormalizeRoot(string root)
    {
        if (!Path.IsPathFullyQualified(root)) throw new ArgumentException("Storage root must be absolute.", nameof(root));
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    }
}
