using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using PCL.Core.Utils;

namespace PCL.Core.App.Storage;

/// <summary>Codec for scalar configuration paths and Java preference JSON.</summary>
public static class PortableConfigPaths
{
    public static string Transform(string key, string value, bool isWrite) =>
        StorageLayout.Current.IsPortable ? Transform(key, value, isWrite, StorageLayout.Current.Root) : value;

    public static string Transform(string key, string value, bool isWrite, string root)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        if (key == "LaunchFolders") return string.Join("|", value.Split('|').Select(entry => entry.Contains('>')
            ? entry[..(entry.IndexOf('>') + 1)] + TransformPath(entry[(entry.IndexOf('>') + 1)..], isWrite, root) : entry));
        if (key == "LaunchArgumentJavaUser")
        {
            if (JsonCompat.ParseNode(value) is not JsonArray javas) return value;
            foreach (var java in javas.OfType<JsonObject>()) TransformJavaObject(java, path => TransformPath(path, isWrite, root));
            return javas.ToJsonString();
        }
        if (key is not ("LaunchFolderSelect" or "LaunchArgumentJavaSelect" or "VersionArgumentJavaSelect")) return value;
        if (value is "自动选择" or "使用全局设置") return value;
        if (value.TrimStart().StartsWith('{')) return TransformJavaPreference(value, path => TransformPath(path, isWrite, root));
        // Plain Java mode names are not file paths.
        if (key != "LaunchFolderSelect" && !IsReference(value) && !Path.IsPathRooted(value) && !value.Contains('/') && !value.Contains('\\')) return value;
        return TransformPath(value, isWrite, root);
    }

    internal static string TransformJavaPreference(string value, Func<string, string> transform)
    {
        if (JsonCompat.ParseNode(value) is not JsonObject preference) return value;
        TransformJavaObject(preference, transform);
        return preference.ToJsonString();
    }

    private static void TransformJavaObject(JsonObject preference, Func<string, string> transform)
    {
        // ExistingJava uses JavaExePath; older CE versions stored a Java object with Path.
        foreach (var key in new[] { "JavaExePath", "Path" })
            if (preference[key] is JsonValue path && path.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)) preference[key] = transform(text);
    }

    private static bool IsReference(string value) => value.StartsWith(PortablePathReference.RelativePrefix, StringComparison.Ordinal) || value.StartsWith(PortablePathReference.ExternalPrefix, StringComparison.Ordinal);
    private static string TransformPath(string value, bool isWrite, string root)
    {
        if (IsReference(value))
            return isWrite ? PortablePathReference.Encode(PortablePathReference.Resolve(value, root), root) : PortablePathReference.Resolve(value, root);
        if (value.Contains('$')) value = value.Replace("$", root + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        return isWrite ? PortablePathReference.Encode(value, root) : PortablePathReference.Resolve(value, root);
    }
}
