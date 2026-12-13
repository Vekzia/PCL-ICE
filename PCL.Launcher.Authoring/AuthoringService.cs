using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using PCL.Core.App.Storage;
using PCL.Core.App.Configuration;
using PCL.Launcher.Contracts;

namespace PCL.Launcher.Authoring;

/// <summary>Builds a distribution only from the declared base files and selected dependency closure.</summary>
public sealed class AuthoringService
{
    private readonly string _templateRoot;
    private readonly string _expectedBuildId;
    public FeatureManifest Template { get; }

    public AuthoringService(string templateRoot, string? expectedBuildId = null)
    {
        _templateRoot = Path.GetFullPath(templateRoot);
        RejectLinks(_templateRoot, _templateRoot);
        _expectedBuildId = expectedBuildId ?? typeof(AuthoringService).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(x => x.Key == "IceBuildId")?.Value ?? "local-dev";
        Template = FeatureManifest.Read(Path.Combine(_templateRoot, FeatureManifest.FileName));
        ValidateManifest(_templateRoot, Template);
    }

    public IReadOnlyList<FeatureModuleManifest> ResolveSelection(IEnumerable<string> moduleIds)
    {
        var map = Template.Modules.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var result = new List<FeatureModuleManifest>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in moduleIds) Visit(id);
        return result;

        void Visit(string id)
        {
            if (visited.Contains(id)) return;
            if (!map.TryGetValue(id, out var module)) throw new InvalidDataException("Unknown feature module: " + id);
            if (!visiting.Add(id)) throw new InvalidDataException("Feature dependency cycle: " + id);
            foreach (var dependency in module.Requires) Visit(dependency);
            visiting.Remove(id);
            visited.Add(id);
            result.Add(module);
        }
    }

    public Task<AuthoringResult> ExportAsync(AuthoringRequest request,
        IProgress<AuthoringProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Task.Run(() => Export(request, progress, cancellationToken), cancellationToken);

    private AuthoringResult Export(AuthoringRequest request, IProgress<AuthoringProgress>? progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Destination);
        if (request.IncludeCredentials && request.SourceDataRoot is null) throw new InvalidDataException("Credential export requires a data source.");
        ct.ThrowIfCancellationRequested();
        var destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.Destination));
        if (IsWithin(destination, _templateRoot) || IsWithin(_templateRoot, destination))
            throw new InvalidDataException("The export must be separate from the template directory.");
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("The destination already exists. Select a new distribution directory.");
        var parent = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("A destination parent is required.");
        Directory.CreateDirectory(parent);
        RejectLinks(parent, parent);
        var presetSourceRoot = request.PresetSourceRoot ?? request.SourceDataRoot ?? Path.Combine(_templateRoot, "IceData");
        var preset = (request.Preset with
        {
            Settings = request.Preset.Settings.Select(setting => setting.Value.ValueKind == JsonValueKind.String
                ? setting with { Value = JsonSerializer.SerializeToElement(PortableConfigPaths.Transform(setting.Key, setting.Value.GetString()!, true, presetSourceRoot)) }
                : setting).ToArray()
        }).Validate(Path.Combine(destination, "IceData"));
        foreach (var setting in preset.Settings) PresetSettingCatalog.Validate(setting);
        var modules = ResolveSelection(request.ModuleIds);
        var files = Template.BaseFiles.Concat(modules.SelectMany(x => x.Files)).ToArray();
        if (Template.BaseFiles.Count == 0) throw new InvalidDataException("A precompiled template requires a base file list.");
        progress?.Report(new("Validating", 0, files.Length));
        ValidateManifest(_templateRoot, Template);
        var staging = Path.Combine(parent, ".ice-authoring-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var fileCount = 0;
        long bytes = 0;
        try
        {
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                var source = ResolvePath(_templateRoot, file.Path);
                var target = ResolvePath(staging, file.Path);
                CopyAndVerify(source, target, file.Sha256, ct);
                fileCount++;
                bytes += new FileInfo(target).Length;
                progress?.Report(new("Copying", fileCount, files.Length, file.Path));
            }
            if (request.SourceDataRoot is { } sourceData)
            {
                var dataRoot = Path.GetFullPath(sourceData);
                if (IsWithin(destination, dataRoot) || IsWithin(dataRoot, destination))
                    throw new InvalidDataException("The data source and export directory must be separate.");
                foreach (var relative in EnumerateData(dataRoot, request.IncludeCredentials))
                {
                    ct.ThrowIfCancellationRequested();
                    var source = ResolvePath(dataRoot, relative);
                    var target = ResolvePath(staging, "IceData/" + relative);
                    var hash = Hash(source);
                    CopyAndVerify(source, target, hash, ct);
                    if (relative.Equals("Shared/config.v1.json", StringComparison.OrdinalIgnoreCase)) ValidatePortableConfig(target);
                    bytes += new FileInfo(target).Length;
                    fileCount++;
                    progress?.Report(new("Copying", fileCount, fileCount, "IceData/" + relative));
                }
            }
            var presetPath = Path.Combine(staging, DistributionPreset.FileName);
            preset.Write(presetPath);
            var outputManifest = Template with
            {
                Modules = modules,
                Preset = new FeatureFileManifest { Path = DistributionPreset.FileName, Sha256 = Hash(presetPath) }
            };
            outputManifest.Write(Path.Combine(staging, FeatureManifest.FileName));
            ct.ThrowIfCancellationRequested();
            progress?.Report(new("Verifying", 0, files.Length));
            ValidateManifest(staging, outputManifest);
            DistributionPreset.Read(presetPath).Validate(Path.Combine(staging, "IceData"));
            ct.ThrowIfCancellationRequested();
            progress?.Report(new("Publishing", files.Length, files.Length));
            Directory.Move(staging, destination);
            return new AuthoringResult(destination, outputManifest, fileCount + 2, bytes + new FileInfo(Path.Combine(destination, DistributionPreset.FileName)).Length
                + new FileInfo(Path.Combine(destination, FeatureManifest.FileName)).Length);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    private void ValidateManifest(string root, FeatureManifest manifest)
    {
        _ = FeatureModuleLoader.Validate(root, manifest, new FeatureRuntimeIdentity(_expectedBuildId, manifest.Rid, manifest.RuntimeFlavor));
        foreach (var file in manifest.BaseFiles.Concat(manifest.Modules.SelectMany(module => module.Files)))
        {
            if (file.Path.Split('/')[0].Equals("IceData", StringComparison.OrdinalIgnoreCase)
                || file.Path.Equals(DistributionPreset.FileName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("User data and preset metadata must not be application template files.");
        }
    }

    internal static string ResolvePath(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.Contains('\\') || relative.Contains(':') || relative.Contains('\0')
            || relative.StartsWith('/') || relative.Split('/').Any(x => x is "" or "." or ".."))
            throw new InvalidDataException("Invalid relative template path.");
        var path = Path.GetFullPath(relative.Replace('/', Path.DirectorySeparatorChar), root);
        if (!IsWithin(path, root) || path == Path.GetFullPath(root)) throw new InvalidDataException("Template path escapes its root.");
        return path;
    }

    private static IEnumerable<string> EnumerateData(string root, bool includeCredentials)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        RejectLinks(root, root);
        return Walk(root).Order(StringComparer.Ordinal).ToArray();
        IEnumerable<string> Walk(string directory)
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                RejectLinks(root, entry);
                var relative = Path.GetRelativePath(root, entry).Replace(Path.DirectorySeparatorChar, '/');
                var top = relative.Split('/')[0];
                if (top.Equals("Temp", StringComparison.OrdinalIgnoreCase) || top.Equals("Logs", StringComparison.OrdinalIgnoreCase)
                    || top.Equals("Cache", StringComparison.OrdinalIgnoreCase) || top.Equals("Local", StringComparison.OrdinalIgnoreCase)
                    || top.Equals("modules", StringComparison.OrdinalIgnoreCase) || top.Equals("templates", StringComparison.OrdinalIgnoreCase)
                    || relative.Equals("Data/Log", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("Data/Log/", StringComparison.OrdinalIgnoreCase)
                    || relative.Equals("Data/Logs", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("Data/Logs/", StringComparison.OrdinalIgnoreCase)) continue;
                if (Directory.Exists(entry))
                {
                    foreach (var child in Walk(entry)) yield return child;
                }
                else
                {
                    var name = Path.GetFileName(entry);
                    if (name.Equals(FeatureManifest.FileName, StringComparison.OrdinalIgnoreCase) || name.Equals(DistributionPreset.FileName, StringComparison.OrdinalIgnoreCase)
                        || name.StartsWith("PCL.Launcher", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)) continue;
                    var portableVault = relative.Equals("Shared/credentials.v1.vault", StringComparison.OrdinalIgnoreCase);
                    if (name.StartsWith("credentials.", StringComparison.OrdinalIgnoreCase) || name.Contains(".vault", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!includeCredentials || !portableVault) continue;
                    }
                    if (name.StartsWith("UserKey", StringComparison.OrdinalIgnoreCase) || name.Equals("machine-id", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("key", StringComparison.OrdinalIgnoreCase) || name.Equals("keys.json", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("machine.key", StringComparison.OrdinalIgnoreCase) || name.StartsWith("profiles.", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Legacy machine-bound credential material requires migration before export.");
                    if (top.Equals("Shared", StringComparison.OrdinalIgnoreCase) && name.StartsWith("config", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!relative.Equals("Shared/config.v1.json", StringComparison.OrdinalIgnoreCase)) continue;
                        ValidatePortableConfig(entry);
                    }
                    yield return relative;
                }
            }
        }
    }

    private static void ValidatePortableConfig(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid portable shared configuration.");
        var sensitiveKeys = LegacyPortableMigration.EncryptedKeys.Concat(LegacyPortableMigration.PlainSensitiveKeys).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate shared configuration property.");
            var value = property.Value;
            if (sensitiveKeys.Contains(property.Name) && value.ValueKind is not JsonValueKind.Null
                && (value.ValueKind != JsonValueKind.String || !string.IsNullOrWhiteSpace(value.GetString())))
                throw new InvalidDataException("Legacy credentials in shared configuration require migration before export.");
        }
    }

    private static void CopyAndVerify(string source, string target, string sha256, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[128 * 1024];
            int read;
            while ((read = input.Read(buffer)) > 0) { ct.ThrowIfCancellationRequested(); output.Write(buffer, 0, read); }
            output.Flush(true);
        }
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(target, File.GetUnixFileMode(source));
        if (!string.Equals(Hash(target), sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("File changed while exporting: " + Path.GetFileName(source));
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static bool IsWithin(string path, string root)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path));
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static void RejectLinks(string root, string path)
    {
        var current = new DirectoryInfo(Path.GetFullPath(root));
        if ((current.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked template/data roots are unsupported.");
        var relative = Path.GetRelativePath(current.FullName, Path.GetFullPath(path));
        var candidate = current.FullName;
        foreach (var part in relative.Split(Path.DirectorySeparatorChar))
        {
            if (part == ".") continue;
            candidate = Path.Combine(candidate, part);
            if ((File.GetAttributes(candidate) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked template/data entries are unsupported.");
        }
    }
}
