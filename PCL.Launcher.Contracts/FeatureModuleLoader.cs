using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;

namespace PCL.Launcher.Contracts;

public sealed record FeatureRuntimeIdentity(string BuildId, string Rid, string RuntimeFlavor);

/// <summary>Only the explicit manifest inventory is executable. Validation completes before any entry runs.</summary>
public sealed class FeatureModuleLoader : IFeatureCapabilities
{
    private readonly IReadOnlyList<ILauncherFeatureModule> _modules;
    private bool _registered;
    public IReadOnlySet<string> ModuleIds { get; }
    public bool IsAvailable(string moduleId) => ModuleIds.Contains(moduleId);
    public FeatureManifest Manifest { get; }
    public string Root { get; }

    private FeatureModuleLoader(string root, FeatureManifest manifest, IReadOnlyList<ILauncherFeatureModule> modules)
    {
        Root = root;
        Manifest = manifest;
        _modules = modules;
        ModuleIds = modules.Select(module => module.Id).ToFrozenSet(StringComparer.Ordinal);
    }

    public static FeatureModuleLoader Load(string root, FeatureRuntimeIdentity expected)
    {
        root = Path.GetFullPath(root);
        var manifest = FeatureManifest.Read(ResolvePath(root, FeatureManifest.FileName));
        var ordered = Validate(root, manifest, expected);
        // Retain exactly the hashed bytes; never reopen an entry after validation to execute changed bytes.
        var images = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var fileNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var module in ordered)
        foreach (var file in module.Files.Where(file => file.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
        {
            var bytes = ReadVerifiedFile(root, file);
            using var pe = new PEReader(new MemoryStream(bytes, writable: false));
            if (!pe.HasMetadata) continue;
            var metadata = pe.GetMetadataReader();
            if (!metadata.IsAssembly) throw new InvalidDataException($"Feature file is not an assembly: {file.Path}");
            var name = metadata.GetString(metadata.GetAssemblyDefinition().Name);
            if (name == "PCL.Launcher" || !images.TryAdd(name, bytes))
                throw new InvalidDataException($"Duplicate or host feature assembly: {name}");
            owners.Add(name, module.Id);
            fileNames.Add(file.Path, name);
        }
        var availableBase = manifest.BaseFiles.Where(file => file.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(file => Path.GetFileNameWithoutExtension(file.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sharedDependencies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (manifest.BaseFiles.Count == 0)
            sharedDependencies.UnionWith(Directory.EnumerateFiles(root, "*.dll").Where(path => !Path.GetFileName(path).StartsWith("PCL.Launcher.Features.", StringComparison.Ordinal)).Select(Path.GetFileNameWithoutExtension));
        var map = ordered.ToDictionary(module => module.Id, StringComparer.Ordinal);
        var loadedNames = AssemblyLoadContext.Default.Assemblies.Select(assembly => assembly.GetName().Name!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, bytes) in images)
        {
            if (loadedNames.Contains(name)) throw new InvalidDataException($"Feature assembly already loaded outside manifest: {name}");
            using var pe = new PEReader(new MemoryStream(bytes, writable: false));
            var metadata = pe.GetMetadataReader();
            foreach (var handle in metadata.AssemblyReferences)
            {
                var dependency = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
                if (dependency == "PCL.Launcher") throw new InvalidDataException($"Feature references host executable: {name}");
                if (owners.TryGetValue(dependency, out var owner) && owner != owners[name])
                {
                    if (!map[owners[name]].Requires.Contains(owner, StringComparer.Ordinal)
                        || !owner.StartsWith("support.", StringComparison.Ordinal))
                        throw new InvalidDataException($"Undeclared or concrete feature dependency: {name} -> {dependency}");
                }
                else if (!owners.ContainsKey(dependency) && (dependency.StartsWith("PCL.Launcher.Features.", StringComparison.Ordinal)
                    || (!availableBase.Contains(dependency) && !sharedDependencies.Contains(dependency))))
                    throw new InvalidDataException($"Missing assembly dependency: {dependency}");
            }
        }
        // Resolve private, inventoried dependencies only, including libraries owned by a feature.
        Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
        {
            if (name.Name is null || !images.TryGetValue(name.Name, out var bytes)) return null;
            return context.LoadFromStream(new MemoryStream(bytes, writable: false));
        }
        AssemblyLoadContext.Default.Resolving += Resolve;
        try
        {
            var modules = new List<ILauncherFeatureModule>();
            foreach (var module in ordered)
            {
                if (!fileNames.TryGetValue(module.Assembly, out var assemblyName)) throw new InvalidDataException($"Entry is not a managed assembly: {module.Id}");
                if (!images.TryGetValue(assemblyName, out var bytes)) throw new InvalidDataException($"Missing managed entry: {module.Id}");
                var assembly = AssemblyLoadContext.Default.Assemblies.FirstOrDefault(item => item.GetName().Name == assemblyName)
                    ?? AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(bytes, writable: false));
                var type = assembly.GetType(module.EntryType, throwOnError: true)!;
                if (!type.IsPublic || type.IsAbstract || type.ContainsGenericParameters
                    || !typeof(ILauncherFeatureModule).IsAssignableFrom(type) || type.GetConstructor(Type.EmptyTypes) is null)
                    throw new InvalidDataException($"Invalid module entry: {module.EntryType}");
                var entry = (ILauncherFeatureModule)Activator.CreateInstance(type)!;
                if (entry.Id != module.Id || entry.ApiVersion != manifest.ApiVersion)
                    throw new InvalidDataException($"Module identity/API mismatch: {module.Id}");
                modules.Add(entry);
            }
            return new FeatureModuleLoader(root, manifest, modules);
        }
        catch
        {
            AssemblyLoadContext.Default.Resolving -= Resolve;
            throw;
        }
    }

    public void Register(IServiceCollection services, IPageContributionRegistry pages, IFeatureLifecycleRegistry lifecycle)
    {
        if (_registered) throw new InvalidOperationException("Feature contributions already registered.");
        _registered = true;
        foreach (var module in _modules) module.RegisterServices(services);
        foreach (var module in _modules) module.ContributePages(pages);
        foreach (var module in _modules) module.RegisterLifecycle(lifecycle);
    }

    public static IReadOnlyList<FeatureModuleManifest> Validate(string root, FeatureManifest manifest, FeatureRuntimeIdentity expected)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(expected);
        if (manifest.SchemaVersion != FeatureManifest.CurrentSchemaVersion || manifest.ApiVersion != FeatureManifest.CurrentApiVersion)
            throw new InvalidDataException("Feature manifest schema/API mismatch.");
        if (string.IsNullOrWhiteSpace(expected.BuildId) || !Regex.IsMatch(expected.Rid, @"\A(win|linux|osx)-(x64|arm64)\z")
            || expected.RuntimeFlavor is not ("framework-dependent" or "self-contained")
            || manifest.BuildId != expected.BuildId || manifest.Rid != expected.Rid || manifest.RuntimeFlavor != expected.RuntimeFlavor)
            throw new InvalidDataException("Feature manifest build/RID/runtime mismatch.");
        if (manifest.Modules is null || manifest.BaseFiles is null || manifest.Modules.Count > 128 || manifest.BaseFiles.Count > 8192)
            throw new InvalidDataException("Invalid feature manifest inventory.");
        var map = new Dictionary<string, FeatureModuleManifest>(StringComparer.Ordinal);
        var owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.BaseFiles) ValidateFile(file);
        if (manifest.Preset is { } preset) ValidateFile(preset);
        foreach (var module in manifest.Modules)
        {
            if (module is null || module.Id is null || !Regex.IsMatch(module.Id, @"\A[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*\z")
                || !map.TryAdd(module.Id, module) || module.Version is null
                || !Regex.IsMatch(module.Version, @"\A\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?\z")
                || string.IsNullOrWhiteSpace(module.EntryType) || module.EntryType.Contains(',')
                || module.Requires is null || module.Requires.Count > 128 || module.Requires.Any(string.IsNullOrWhiteSpace)
                || module.Requires.Distinct(StringComparer.Ordinal).Count() != module.Requires.Count
                || module.Requires.Contains(module.Id, StringComparer.Ordinal)
                || module.Files is null || module.Files.Count is < 1 or > 4096)
                throw new InvalidDataException("Invalid or duplicate feature module.");
            if (!module.Assembly.EndsWith(".dll", StringComparison.Ordinal) || !module.Files.Any(file => file?.Path == module.Assembly))
                throw new InvalidDataException($"Module assembly is not hashed: {module.Id}");
            foreach (var file in module.Files) ValidateFile(file);
        }
        var result = new List<FeatureModuleManifest>();
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in manifest.Modules) Visit(module.Id);
        return result;

        void ValidateFile(FeatureFileManifest file)
        {
            if (file is null || file.Sha256 is null || !Regex.IsMatch(file.Sha256, @"\A[0-9a-fA-F]{64}\z"))
                throw new InvalidDataException("Feature file requires SHA-256.");
            var path = ResolvePath(root, file.Path);
            if (file.Path == FeatureManifest.FileName || !owners.Add(path)) throw new InvalidDataException($"Feature file has multiple owners: {file.Path}");
            _ = ReadVerifiedFile(root, file);
        }
        void Visit(string id)
        {
            if (visited.Contains(id)) return;
            if (!map.TryGetValue(id, out var module)) throw new InvalidDataException($"Missing feature dependency: {id}");
            if (!visiting.Add(id)) throw new InvalidDataException($"Feature dependency cycle: {id}");
            foreach (var required in module.Requires) Visit(required);
            visiting.Remove(id);
            visited.Add(id);
            result.Add(module);
        }
    }

    public static byte[] ReadVerifiedFile(string root, FeatureFileManifest file)
    {
        var bytes = File.ReadAllBytes(ResolvePath(root, file.Path));
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(file.Sha256)))
            throw new InvalidDataException($"Feature hash mismatch: {file.Path}");
        return bytes;
    }

    public static string ResolvePath(string root, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Any(char.IsControl) || relativePath.Contains('\\') || relativePath.Contains(':')
            || Path.IsPathRooted(relativePath) || relativePath.Split('/').Any(part => part is "" or "." or ".." || part.EndsWith(' ') || part.EndsWith('.')))
            throw new InvalidDataException("Feature path must be a canonical relative path.");
        root = Path.GetFullPath(root);
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Feature root is a symbolic link.");
        var path = root;
        foreach (var part in relativePath.Split('/'))
        {
            path = Path.Combine(path, part);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Feature path traverses a symbolic link.");
        }
        var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(path).StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Feature path escapes package root.");
        return path;
    }
}
