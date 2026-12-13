using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Text.Json.Serialization;
using PCL.Core.App.Storage;

namespace PCL.Core.App.Configuration;

/// <summary>A distribution's fixed settings take precedence over ordinary configuration files.</summary>
public interface IConfigurationPolicy
{
    bool TryGetForcedValue(string key, ConfigSource source, object? context, out JsonElement value);
    bool CanWrite(string key, ConfigSource source, object? context);
}

public sealed class UnrestrictedConfigurationPolicy : IConfigurationPolicy
{
    public static UnrestrictedConfigurationPolicy Instance { get; } = new();
    public bool TryGetForcedValue(string key, ConfigSource source, object? context, out JsonElement value)
    { value = default; return false; }
    public bool CanWrite(string key, ConfigSource source, object? context) => true;
}

public sealed record FixedConfigurationValue(
    [property: JsonRequired] string Key,
    [property: JsonRequired] ConfigSource Source,
    [property: JsonRequired] JsonElement Value, string? Instance = null);

/// <summary>Copies both the rules and JSON values; caller mutations cannot change an installed policy.</summary>
public sealed class PresetConfigurationPolicy : IConfigurationPolicy
{
    private readonly FixedConfigurationValue[] _rules;
    private readonly string _dataRoot;

    public PresetConfigurationPolicy(string dataRoot, IEnumerable<FixedConfigurationValue> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _dataRoot = Path.GetFullPath(dataRoot);
        _rules = rules.Select(rule => rule is null ? throw new InvalidDataException("Empty preset setting.") : rule with { Value = rule.Value.Clone() }).ToArray();
        var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in _rules)
        {
            if (string.IsNullOrWhiteSpace(rule.Key) || !Enum.IsDefined(rule.Source))
                throw new InvalidDataException("A preset setting has an invalid key or source.");
            if (rule.Source == ConfigSource.SharedEncrypt)
                throw new InvalidDataException("Credentials cannot be included in fixed configuration rules.");
            if (rule.Value.ValueKind == JsonValueKind.Undefined)
                throw new InvalidDataException("A preset setting has no value.");
            if (rule.Source != ConfigSource.GameInstance && rule.Instance is not null)
                throw new InvalidDataException("An instance selector is only valid for instance settings.");
            var identity = $"{rule.Source}:{rule.Key}:{rule.Instance ?? "*"}";
            if (!identities.Add(identity)) throw new InvalidDataException("Duplicate fixed configuration rule: " + rule.Key);
            if (rule.Instance is not null) _ = ResolveInstance(rule.Instance);
        }
    }

    public IReadOnlyList<FixedConfigurationValue> Rules => _rules.Select(rule => rule with { Value = rule.Value.Clone() }).ToArray();

    public bool TryGetForcedValue(string key, ConfigSource source, object? context, out JsonElement value)
    {
        var instance = context?.ToString();
        var candidates = _rules.Where(rule => rule.Source == source && rule.Key == key);
        var rule = source == ConfigSource.GameInstance
            ? candidates.FirstOrDefault(candidate => candidate.Instance is not null && instance is not null &&
                string.Equals(ResolveInstance(candidate.Instance), Path.TrimEndingDirectorySeparator(Path.GetFullPath(instance)),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                ?? candidates.FirstOrDefault(candidate => candidate.Instance is null)
            : candidates.FirstOrDefault();
        value = rule?.Value.Clone() ?? default;
        if (rule is not null && value.ValueKind == JsonValueKind.String)
            value = JsonSerializer.SerializeToElement(PortableConfigPaths.Transform(key, value.GetString()!, false, _dataRoot));
        return rule is not null;
    }

    public bool CanWrite(string key, ConfigSource source, object? context) => !TryGetForcedValue(key, source, context, out _);

    private string ResolveInstance(string path)
    {
        if (Path.IsPathRooted(path) || path.Contains('\\') || path.Contains(':') || path.Split('/').Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Preset instance selectors must be canonical relative paths.");
        var full = Path.GetFullPath(path, _dataRoot);
        var relative = Path.GetRelativePath(_dataRoot, full);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Preset instance selector escapes the data root.");
        return Path.TrimEndingDirectorySeparator(full);
    }
}

public static class ConfigurationPolicy
{
    private static IConfigurationPolicy _current = UnrestrictedConfigurationPolicy.Instance;
    private static int _revision;
    public static IConfigurationPolicy Current => Volatile.Read(ref _current);
    public static int Revision => Volatile.Read(ref _revision);
    public static event Action? Changed;
    public static void Apply(IConfigurationPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        Volatile.Write(ref _current, policy);
        Interlocked.Increment(ref _revision);
        Changed?.Invoke();
    }
    public static void Reset() => Apply(UnrestrictedConfigurationPolicy.Instance);
    public static bool TryGetForced<T>(string key, ConfigSource source, object? context, [MaybeNullWhen(false)] out T value)
    {
        if (!Current.TryGetForcedValue(key, source, context, out var element)) { value = default; return false; }
        try
        {
            value = DeserializeForced<T>(key, element);
            return true;
        }
        catch (JsonException error) { throw new InvalidDataException("Invalid fixed configuration value: " + key, error); }
    }
    public static T DeserializeForced<T>(string key, JsonElement element)
    {
        var value = element.Deserialize<T>(PCL.Core.Utils.JsonCompat.SerializerOptions)!;
        if (value is null && default(T) is not null) throw new JsonException("Null value for non-nullable setting.");
        return value;
    }

    public static bool CanWrite(string key, ConfigSource source, object? context = null) => Current.CanWrite(key, source, context);
}
