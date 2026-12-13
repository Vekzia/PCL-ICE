using System;
using System.IO;
using PCL.Core.IO;
using PCL.Core.Utils.OS;
using Special = System.Environment.SpecialFolder;

namespace PCL.Core.App;

/// <summary>
/// Application global paths.<br /> <b>NOTE</b>: The behaviors of all path strings
/// depends on <see cref="Path" /> API provided by .NET standard library. You should use
/// <see cref="Path" /> and other APIs relative to it to process any path string from this
/// service, rather than concat paths manually.
/// </summary>
public static class Paths
{
    static Paths()
    {
#if DEBUG
        const string name = "PCLCE_Debug";
        const string oldName = ".PCLCEDebug";
        const string linuxName = "pcl-ce-debug";
#else
        const string name = "PCLCE";
        const string oldName = ".PCLCE";
        const string linuxName = "pcl-ce";
#endif
        PackageKind = _ReadPackageKind();
        var dataOverride = Environment.GetEnvironmentVariable("PCL_DATA_DIR");
        if (OperatingSystem.IsWindows())
        {
            // Deliberately fail visibly on a read-only volume; never silently split a portable install.
            var root = string.IsNullOrWhiteSpace(dataOverride)
                ? Path.Combine(DefaultDirectory, "IceData")
                : Path.GetFullPath(ExpandUserPath(dataOverride), DefaultDirectory);
            Layout = new Storage.StorageLayout(root);
        }
        else
        {
            var appName = XdgPaths.IsLinux ? linuxName : name;
            var data = Path.Combine(DefaultDirectory, "PCL");
            if (!string.IsNullOrWhiteSpace(dataOverride))
                data = Path.GetFullPath(ExpandUserPath(dataOverride), DefaultDirectory);
            else if (!string.IsNullOrWhiteSpace(PackageKind) || !_CanWriteDirectory(DefaultDirectory))
                data = XdgPaths.IsLinux ? Path.Combine(XdgPaths.DataHome, appName)
                    : Path.Combine(Environment.GetFolderPath(Special.UserProfile), "PCLCE");
            var shared = XdgPaths.IsLinux ? Path.Combine(XdgPaths.ConfigHome, appName) : GetSpecialPath(Special.ApplicationData, name);
            var local = XdgPaths.IsLinux ? Path.Combine(XdgPaths.CacheHome, appName) : GetSpecialPath(Special.LocalApplicationData, name);
            var state = XdgPaths.IsLinux ? Path.Combine(XdgPaths.StateHome, appName) : local;
            Layout = new Storage.StorageLayout(data, false, data, shared, local, state, Path.Combine(Path.GetTempPath(), appName));
        }
        OldSharedData = XdgPaths.IsLinux ? Path.Combine(XdgPaths.ConfigHome, oldName) : GetSpecialPath(Special.ApplicationData, oldName);
        Layout.CreateDirectories();
    }

    /// <summary>The once-selected immutable layout.</summary>
    public static Storage.StorageLayout Layout { get; }

    /// <summary>The default directory used for relative path combining.</summary>
    public static string DefaultDirectory => Basics.ExecutableDirectory;

    /// <summary>当前安装形态，例如 <c>deb</c>、<c>rpm</c>、<c>appimage</c>、<c>macos-app</c>。 便携构建为空。</summary>
    public static string? PackageKind { get; }

    /// <summary>Per-instance data directory.</summary>
    public static string Data => Layout.Data;

    /// <summary>Shared synchronized data directory.</summary>
    public static string SharedData => Layout.Shared;

    /// <summary>
    /// Shared synchronized data directory of old versions.<br /> Keep the value just for
    /// migration, DO NOT USE IT.
    /// </summary>
    public static string OldSharedData { get; set; }

    /// <summary>
    /// Shared local data directory, used to put some large files that can be released or
    /// downloaded back anytime.
    /// </summary>
    public static string SharedLocalData => Layout.Local;

    /// <summary>
    /// State data directory. It must persist while the program is running and must not be
    /// treated as disposable cache.
    /// </summary>
    public static string State => Layout.State;

    /// <summary>
    /// Temporary files directory (can be deleted anytime, except when the program is
    /// running).
    /// </summary>
    public static string Temp => Layout.Temp;

    /// <summary>Get path string relative to a special folder.</summary>
    /// <param name="folder">the special folder</param>
    /// <param name="relative">the relative path</param>
    /// <returns>the path string relative to the special folder</returns>
    public static string GetSpecialPath(Special folder, string relative)
    {
        var folderPath = Environment.GetFolderPath(folder);
        return Path.Combine(folderPath, relative);
    }

    /// <summary>展开以 <c>~</c> 开头的用户目录路径；其他路径原样返回。</summary>
    public static string ExpandUserPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return path;
        path = path.Trim();
        return path switch
        {
            "~" => Environment.GetFolderPath(Special.UserProfile),
            _ when path.StartsWith("~/", StringComparison.Ordinal)
                || path.StartsWith("~\\", StringComparison.Ordinal)
                => Path.Combine(
                    Environment.GetFolderPath(Special.UserProfile),
                    path[2..]),
            _ => path
        };
    }

    private static bool _CanWriteDirectory(string directory)
    {
        return Directories.CanWrite(directory);
    }

    private static string? _ReadPackageKind()
    {
        var kind = Environment.GetEnvironmentVariable("PCL_PACKAGE_KIND");
        if (!string.IsNullOrWhiteSpace(kind))
            return kind.Trim().ToLowerInvariant();

        var candidates = new[]
        {
            Path.Combine(DefaultDirectory, ".package-kind"),
            Path.Combine(DefaultDirectory, "..", "Resources", "package-kind")
        };
        try
        {
            foreach (var marker in candidates)
            {
                if (!File.Exists(marker)) continue;
                var markerKind = File.ReadAllText(marker).Trim().ToLowerInvariant();
                if (!string.IsNullOrEmpty(markerKind)) return markerKind;
            }
        }
        catch
        {
            // 打包标记不可读时按便携构建处理。
        }

        return string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("APPIMAGE"))
            ? null
            : "appimage";
    }
}