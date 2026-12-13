using System.Text.Json;
using System.Text.Json.Serialization;

namespace PCL.Launcher.Contracts;

/// <summary>Explicit package inventory shared by the runtime, publisher and authoring UI.</summary>
public sealed record FeatureManifest
{
    public const int CurrentSchemaVersion = 1;
    public const int CurrentApiVersion = 1;
    public const string FileName = "features.json";
    [JsonRequired] public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public required string BuildId { get; init; }
    [JsonRequired] public int ApiVersion { get; init; } = CurrentApiVersion;
    public required string Rid { get; init; }
    public required string RuntimeFlavor { get; init; }
    [JsonRequired] public IReadOnlyList<FeatureModuleManifest> Modules { get; init; } = [];
    public IReadOnlyList<FeatureFileManifest> BaseFiles { get; init; } = [];
    public FeatureFileManifest? Preset { get; init; }

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32
    };

    public static FeatureManifest Read(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > 4 * 1024 * 1024) throw new InvalidDataException("Feature manifest exceeds size limit.");
        var bytes = File.ReadAllBytes(path);
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        RejectDuplicateProperties(document.RootElement);
        return JsonSerializer.Deserialize<FeatureManifest>(bytes, JsonOptions)
            ?? throw new InvalidDataException("Empty feature manifest.");
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new JsonException($"Duplicate manifest property: {property.Name}");
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicateProperties(item);
    }

    public void Write(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
}

public sealed record FeatureModuleManifest
{
    public required string Id { get; init; }
    public required string Version { get; init; }
    [JsonRequired] public IReadOnlyList<string> Requires { get; init; } = [];
    public required string Assembly { get; init; }
    public required string EntryType { get; init; }
    [JsonRequired] public IReadOnlyList<FeatureFileManifest> Files { get; init; } = [];
}

public sealed record FeatureFileManifest
{
    public required string Path { get; init; }
    public required string Sha256 { get; init; }
}
