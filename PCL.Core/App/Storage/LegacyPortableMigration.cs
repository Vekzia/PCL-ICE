using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PCL.Core.Utils.Secret;
using PCL.Core.Minecraft.Profile;
using PCL.Core.Minecraft.Profile.Models;
using PCL.Core.Utils;
using PCL.Core.App.Configuration.Storage;

namespace PCL.Core.App.Storage;

/// <summary>Copies into a sibling staging directory and publishes only after all credentials verify.</summary>
public static class LegacyPortableMigration
{
    public static readonly string[] EncryptedKeys = ["Profile", "SystemHttpProxy", "SystemMirrorChyanKey", "LinkNaidRefreshToken", "LinkNaidRefreshExpiresAt"];
    public static readonly string[] PlainSensitiveKeys = ["SystemHttpProxyCustomUsername", "SystemHttpProxyCustomPassword"];
    public static readonly string[] FormerEncryptedStateKeys = ["SystemCount", "SystemLaunchCount", "SystemLastVersionReg", "SystemHighestBetaVersionReg", "SystemHighestAlphaVersionReg", "LinkAnnounceCache", "LinkFirstTimeNetTest"];

    public static Task MigrateAsync(string sourceSharedDirectory, string destinationRoot, string password,
        CancellationToken ct = default) => Task.Run(() => Migrate(sourceSharedDirectory, destinationRoot, password, null, null, null, ct), ct);

    /// <param name="sourceDataDirectory">Optional old per-instance PCL directory.</param>
    /// <param name="sourceLocalDirectory">Optional old local cache directory.</param>
    /// <param name="readerFactory">Test seam for a synthetic legacy key protector.</param>
    public static void Migrate(string sourceSharedDirectory, string destinationRoot, string password,
        string? sourceDataDirectory = null, string? sourceLocalDirectory = null,
        Func<string, LegacyCredentialReader>? readerFactory = null, CancellationToken ct = default,
        string? sourceMinecraftDirectory = null, string? sourceJavaDirectory = null)
    {
        sourceSharedDirectory = RequireAbsolute(sourceSharedDirectory);
        destinationRoot = RequireAbsolute(destinationRoot);
        if (!Directory.Exists(sourceSharedDirectory)) throw new DirectoryNotFoundException(sourceSharedDirectory);
        if (Directory.Exists(destinationRoot) || File.Exists(destinationRoot)) throw new IOException("Migration destination must be a new directory.");
        if (PortablePathReference.IsWithin(destinationRoot, sourceSharedDirectory)) throw new ArgumentException("Migration destination must be outside the source.");
        foreach (var source in new[] { sourceDataDirectory, sourceLocalDirectory, sourceMinecraftDirectory, sourceJavaDirectory })
            if (source is not null && PortablePathReference.IsWithin(destinationRoot, RequireAbsolute(source))) throw new ArgumentException("Migration destination must be outside every source.");
        var configFile = new[] { "config.v1.json", "config.json", "Config.json" }
            .Select(name => Path.Combine(sourceSharedDirectory, name)).FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("No legacy shared configuration found.");
        if (new FileInfo(configFile).Length > 32 * 1024 * 1024) throw new InvalidDataException("Legacy configuration exceeds size limit.");
        var configBytes = File.ReadAllBytes(configFile);
        var config = JsonNode.Parse(configBytes) as JsonObject ?? throw new InvalidDataException("Invalid legacy shared configuration.");
        var credentials = new Dictionary<string, string>(StringComparer.Ordinal);
        var legacyProfilesPath = Path.Combine(sourceSharedDirectory, "profiles.json");
        using var reader = readerFactory?.Invoke(Path.Combine(sourceSharedDirectory, "UserKey.bin"))
            ?? ((File.Exists(Path.Combine(sourceSharedDirectory, "UserKey.bin")) || EncryptedKeys.Concat(FormerEncryptedStateKeys).Any(key => config[key] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrEmpty(text) && !text.TrimStart().StartsWith('{')))
                ? new LegacyCredentialReader(Path.Combine(sourceSharedDirectory, "UserKey.bin")) : null);
        foreach (var key in EncryptedKeys)
        {
            ct.ThrowIfCancellationRequested();
            if (config[key] is not { } node) continue;
            var raw = node.ToString();
            if (key == "Profile" && raw.TrimStart().StartsWith('{')) credentials[key] = raw;
            else credentials[key] = raw.Length == 0 ? "" : (reader ?? throw new InvalidDataException("Legacy key is required.")).Decrypt(raw);
            config.Remove(key);
        }
        foreach (var key in PlainSensitiveKeys)
        {
            if (config[key] is not { } node) continue;
            credentials[key] = node.ToString();
            config.Remove(key);
        }
        foreach (var key in FormerEncryptedStateKeys)
        {
            if (config[key] is not JsonValue value || !value.TryGetValue<string>(out var raw) || raw.Length == 0) continue;
            var plaintext = (reader ?? throw new InvalidDataException("Legacy key is required.")).Decrypt(raw);
            config[key] = key == "LinkAnnounceCache" ? JsonValue.Create(plaintext) : JsonNode.Parse(plaintext);
        }
        if (!credentials.ContainsKey("Profile") && File.Exists(legacyProfilesPath))
            credentials["Profile"] = ReadLegacyProfiles(legacyProfilesPath, reader);
        var stage = destinationRoot + ".migration-" + Guid.NewGuid().ToString("N");
        try
        {
            var layout = new StorageLayout(stage);
            layout.CreateDirectories();
            CopyDirectory(sourceSharedDirectory, layout.Shared, ct, true);
                if (sourceDataDirectory is not null) CopyDirectory(RequireAbsolute(sourceDataDirectory), layout.Data, ct);
            if (sourceLocalDirectory is not null) CopyDirectory(RequireAbsolute(sourceLocalDirectory), layout.Local, ct);
            if (sourceMinecraftDirectory is not null) CopyDirectory(RequireAbsolute(sourceMinecraftDirectory), layout.Minecraft, ct);
            if (sourceJavaDirectory is not null) CopyDirectory(RequireAbsolute(sourceJavaDirectory), layout.Java, ct);
            using (var vault = new PasswordCredentialVault(layout.VaultPath))
            {
                vault.Create(password);
                vault.WriteBatch(credentials);
                vault.Lock();
                if (!vault.Unlock(password)) throw new InvalidDataException("Migrated vault verification failed.");
                foreach (var pair in credentials) if (!vault.TryRead(pair.Key, out var value) || value != pair.Value) throw new InvalidDataException("Migrated credential verification failed.");
            }
            var finalLayout = new StorageLayout(destinationRoot);
            var mappings = new List<(string Source, string Target)>();
            if (sourceMinecraftDirectory is not null) mappings.Add((RequireAbsolute(sourceMinecraftDirectory), finalLayout.Minecraft));
            if (sourceJavaDirectory is not null) mappings.Add((RequireAbsolute(sourceJavaDirectory), finalLayout.Java));
            if (sourceDataDirectory is not null) mappings.Add((RequireAbsolute(sourceDataDirectory), finalLayout.Data));
            foreach (var key in new[] { "LaunchFolderSelect", "LaunchArgumentJavaSelect", "VersionArgumentJavaSelect" })
                if (config[key] is JsonValue scalar && scalar.TryGetValue<string>(out var value)) config[key] = Rebase(value, mappings, destinationRoot);
            if (config["LaunchFolders"] is JsonValue foldersValue && foldersValue.TryGetValue<string>(out var folders))
                config["LaunchFolders"] = RebaseFolders(folders, mappings, destinationRoot);
            if (config["LaunchArgumentJavaUser"] is JsonValue javaValue && javaValue.TryGetValue<string>(out var javaJson))
                config["LaunchArgumentJavaUser"] = RebaseJavaList(javaJson, mappings, destinationRoot);
            var localConfigPath = Path.Combine(layout.Data, "config.v1.yml");
            if (File.Exists(localConfigPath) || File.Exists(Path.ChangeExtension(localConfigPath, ".json"))) RebaseYaml(localConfigPath, mappings, destinationRoot);
            if (sourceMinecraftDirectory is not null)
                foreach (var instanceConfigPath in Directory.EnumerateFiles(layout.Minecraft, "config.v1.yml", SearchOption.AllDirectories))
                    if (string.Equals(Path.GetFileName(Path.GetDirectoryName(instanceConfigPath)), "PCL", StringComparison.OrdinalIgnoreCase)) RebaseYaml(instanceConfigPath, mappings, destinationRoot);
            WriteDurable(Path.Combine(layout.Shared, "config.v1.json"), JsonSerializer.SerializeToUtf8Bytes(config));
            if (!File.ReadAllBytes(configFile).AsSpan().SequenceEqual(configBytes)) throw new IOException("Source configuration changed during migration; try again.");
            ct.ThrowIfCancellationRequested();
            Directory.Move(stage, destinationRoot);
        }
        finally { credentials.Clear(); if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }
    private static void RebaseYaml(string path, List<(string Source, string Target)> mappings, string root)
    {
        var config = new YamlFileProvider(path);
        foreach (var key in new[] { "LaunchFolderSelect", "LaunchArgumentJavaSelect", "VersionArgumentJavaSelect" })
            if (config.Exists(key)) config.Set(key, Rebase(config.Get<string>(key), mappings, root));
        if (config.Exists("LaunchFolders")) config.Set("LaunchFolders", RebaseFolders(config.Get<string>("LaunchFolders"), mappings, root));
        if (config.Exists("LaunchArgumentJavaUser")) config.Set("LaunchArgumentJavaUser", RebaseJavaList(config.Get<string>("LaunchArgumentJavaUser"), mappings, root));
        config.Sync();
    }
    private static string RebaseFolders(string folders, List<(string Source, string Target)> mappings, string root) =>
        string.Join("|", folders.Split('|').Select(entry => entry.Contains('>')
            ? entry[..(entry.IndexOf('>') + 1)] + Rebase(entry[(entry.IndexOf('>') + 1)..], mappings, root) : entry));
    private static string RebaseJavaList(string javaJson, List<(string Source, string Target)> mappings, string root)
    {
        var javas = JsonNode.Parse(javaJson) as JsonArray ?? throw new InvalidDataException("Invalid legacy Java list.");
        foreach (var java in javas.OfType<JsonObject>())
            if (java["Path"] is JsonValue path && path.TryGetValue<string>(out var value)) java["Path"] = Rebase(value, mappings, root);
        return javas.ToJsonString();
    }
    private static string Rebase(string value, List<(string Source, string Target)> mappings, string root)
    {
        if (value.TrimStart().StartsWith('{')) return PortableConfigPaths.TransformJavaPreference(value, path => Rebase(path, mappings, root));
        if (!Path.IsPathFullyQualified(value)) return value;
        foreach (var mapping in mappings)
            if (PortablePathReference.IsWithin(value, mapping.Source)) return PortablePathReference.Encode(Path.Combine(mapping.Target, Path.GetRelativePath(mapping.Source, value)), root);
        return PortablePathReference.Encode(value, root);
    }
    private static string ReadLegacyProfiles(string path, LegacyCredentialReader? reader)
    {
        if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new InvalidDataException("Legacy profiles exceed size limit.");
        var root = JsonNode.Parse(File.ReadAllBytes(path)) as JsonObject ?? throw new InvalidDataException("Invalid legacy profiles.");
        if (root["profiles"] is not JsonArray profiles) throw new InvalidDataException("Invalid legacy profiles.");
        var result = new ProfileJson<McProfile> { LastUsed = root["lastUsed"]?.GetValue<int>() ?? -1 };
        foreach (var node in profiles.OfType<JsonObject>())
        {
            var profile = new McProfile
            {
                ProfileId = Guid.NewGuid().ToString("N"), UserName = node["username"]?.ToString() ?? "",
                Uuid = node["uuid"]?.ToString() ?? "", Description = node["desc"]?.ToString() ?? "",
                SkinHeadId = node["skinHeadId"]?.ToString() ?? "", Server = node["server"]?.ToString(), ServerName = node["serverName"]?.ToString(),
                LoginName = Decrypt("name"), Password = Decrypt("password"), ClientToken = Decrypt("clientToken"),
                AccessToken = Decrypt("accessToken"), RefreshToken = Decrypt("refreshToken"), RawJson = Decrypt("rawJson"), TokenType = "Bearer",
                ProfileType = node["type"]?.ToString()?.ToLowerInvariant() switch { "microsoft" => ProfileType.Microsoft, "authlib" => ProfileType.Authlib, _ => ProfileType.Offline }
            };
            if (node["expires"]?.GetValue<long>() is { } expires && expires > 0) profile.ExpiresAt = DateTimeOffset.FromUnixTimeMilliseconds(expires);
            result.Profiles.Add(profile);
            string Decrypt(string key) => string.IsNullOrEmpty(node[key]?.ToString()) ? "" : (reader ?? throw new InvalidDataException("Original legacy key is required.")).Decrypt(node[key]!.ToString());
        }
        return JsonSerializer.Serialize(result, JsonCompat.SerializerOptions);
    }
    private static string RequireAbsolute(string path) => Path.IsPathFullyQualified(path) ? Path.GetFullPath(path) : throw new ArgumentException("Migration paths must be absolute.");
    private static void CopyDirectory(string source, string destination, CancellationToken ct, bool shared = false)
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException(source);
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) throw new IOException("Migration does not follow symbolic links.");
        Directory.CreateDirectory(destination);
        foreach (var entry in Directory.EnumerateFileSystemEntries(source))
        {
            ct.ThrowIfCancellationRequested();
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Migration does not follow symbolic links.");
            var name = Path.GetFileName(entry);
            if (shared && (name.StartsWith("UserKey", StringComparison.OrdinalIgnoreCase) || name.StartsWith("config", StringComparison.OrdinalIgnoreCase) || name.StartsWith("credentials.", StringComparison.OrdinalIgnoreCase) || name.StartsWith("profiles.", StringComparison.OrdinalIgnoreCase))) continue;
            var target = Path.Combine(destination, name);
            if ((attributes & FileAttributes.Directory) != 0) CopyDirectory(entry, target, ct);
            else File.Copy(entry, target, false);
        }
    }
    private static void WriteDurable(string path, byte[] content)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(content);
        stream.Flush(true);
    }
}
