using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PCL.Core.App.Configuration;

/// <summary>Immutable distribution settings, stored separately from writable user configuration.</summary>
public sealed record DistributionPreset
{
    public const int CurrentSchemaVersion = 1;
    public const string FileName = "distribution.preset.json";
    [JsonRequired] public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public string Name { get; init; } = "PCL Ice Edition";
    [JsonRequired] public IReadOnlyList<FixedConfigurationValue> Settings { get; init; } = [];

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new StrictConfigSourceConverter() }
    };

    public static DistributionPreset Read(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > 4 * 1024 * 1024) throw new InvalidDataException("Distribution preset exceeds the size limit.");
        return Read(File.ReadAllBytes(path));
    }

    public static DistributionPreset Read(byte[] bytes)
    {
        if (bytes.Length > 4 * 1024 * 1024) throw new InvalidDataException("Distribution preset exceeds the size limit.");
        using var document = JsonDocument.Parse(bytes);
        RejectDuplicates(document.RootElement);
        var preset = JsonSerializer.Deserialize<DistributionPreset>(bytes, JsonOptions)
            ?? throw new InvalidDataException("Empty distribution preset.");
        if (preset.SchemaVersion != CurrentSchemaVersion || preset.Settings is null || preset.Settings.Count > 10000)
            throw new InvalidDataException("Unsupported distribution preset.");
        return preset;
    }

    public void Write(string path)
    {
        if (SchemaVersion != CurrentSchemaVersion) throw new InvalidDataException("Unsupported distribution preset.");
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }

    public static void ReadAndApply(string path, string dataRoot)
    {
        var preset = Read(path);
        ConfigurationPolicy.Apply(new PresetConfigurationPolicy(dataRoot, preset.Validate(dataRoot).Settings));
    }

    public static void ReadAndApply(byte[] bytes, string dataRoot)
    {
        var preset = Read(bytes);
        ConfigurationPolicy.Apply(new PresetConfigurationPolicy(dataRoot, preset.Validate(dataRoot).Settings));
    }

    public static void LoadAndApply(string path, string dataRoot) => ReadAndApply(path, dataRoot);

    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new JsonException("Duplicate preset property: " + property.Name);
                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicates(item);
    }

    private sealed class StrictConfigSourceConverter : JsonConverter<ConfigSource>
    {
        public override ConfigSource Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String) throw new JsonException("Preset source must be a named scope.");
            return reader.GetString() switch
            {
                nameof(ConfigSource.Shared) => ConfigSource.Shared,
                nameof(ConfigSource.Local) => ConfigSource.Local,
                nameof(ConfigSource.GameInstance) => ConfigSource.GameInstance,
                _ => throw new JsonException("Invalid preset scope.")
            };
        }
        public override void Write(Utf8JsonWriter writer, ConfigSource value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
    }

    /// <summary>Validate and clone a recipe before it is handed to a packaging operation.</summary>
    public DistributionPreset Validate(string dataRoot)
    {
        if (SchemaVersion != CurrentSchemaVersion || Settings is null || Settings.Count > 10000)
            throw new InvalidDataException("Unsupported distribution preset.");
        var policy = new PresetConfigurationPolicy(dataRoot, Settings);
        foreach (var setting in policy.Rules) PresetPreferenceCatalog.Validate(setting);
        return this with { Settings = policy.Rules.ToArray() };
    }
}
