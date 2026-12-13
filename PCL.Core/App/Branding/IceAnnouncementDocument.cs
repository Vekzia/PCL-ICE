using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PCL.Core.App.Branding;

/// <summary>Localized operations content is data, never a runtime XAML or arbitrary command.</summary>
public sealed class IceLocalizedText : Dictionary<string, string>
{
    public string Resolve(string? languageCode)
    {
        if (languageCode is not null && TryGetValue(languageCode, out var exact)) return exact;
        var preferred = languageCode?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true ? "zh-CN" : "en-US";
        return TryGetValue(preferred, out var text) ? text : this.GetValueOrDefault("en-US", "");
    }

    public void Validate(string field)
    {
        if (!TryGetValue("en-US", out var english) || string.IsNullOrWhiteSpace(english)
            || !TryGetValue("zh-CN", out var chinese) || string.IsNullOrWhiteSpace(chinese)
            || Values.Any(value => value is null || value.Length > 32_768))
            throw new JsonException(field + " requires nonempty en-US and zh-CN text with bounded lengths.");
    }
}

[JsonConverter(typeof(IceAnnouncementActionKindConverter))]
public enum IceAnnouncementActionKind
{
    OpenUrl,
    OpenFeature
}

/// <summary>Operations action kinds use exact string names; numeric enum coercion is not part of the schema.</summary>
public sealed class IceAnnouncementActionKindConverter : JsonConverter<IceAnnouncementActionKind>
{
    public override IceAnnouncementActionKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String ? reader.GetString() switch
        {
            "OpenUrl" => IceAnnouncementActionKind.OpenUrl,
            "OpenFeature" => IceAnnouncementActionKind.OpenFeature,
            _ => throw new JsonException("Unknown Ice announcement action kind.")
        } : throw new JsonException("Ice announcement action kind must be a string.");

    public override void Write(Utf8JsonWriter writer, IceAnnouncementActionKind value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value switch
        {
            IceAnnouncementActionKind.OpenUrl => "OpenUrl",
            IceAnnouncementActionKind.OpenFeature => "OpenFeature",
            _ => throw new JsonException("Unknown Ice announcement action kind.")
        });
}

public sealed record IceAnnouncementAction
{
    [JsonRequired, JsonPropertyName("kind")] public IceAnnouncementActionKind Kind { get; init; }
    [JsonRequired, JsonPropertyName("target")] public string Target { get; init; } = "";

    public bool IsValid => Kind switch
    {
        IceAnnouncementActionKind.OpenUrl => Uri.TryCreate(Target, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0,
        IceAnnouncementActionKind.OpenFeature => Target is not null && Regex.IsMatch(Target, @"\A[a-z][a-z0-9.-]{0,79}\z"),
        _ => false
    };

    public bool IsAvailable(IIceFeatureNavigator? navigator) => IsValid
        && (Kind == IceAnnouncementActionKind.OpenUrl || navigator?.IsAvailable(Target) == true);
}

/// <summary>Optional capability supplied by the shell/module host; operations code does not reference pages.</summary>
public interface IIceFeatureNavigator
{
    bool IsAvailable(string featureId);
    bool TryOpen(string featureId);
}

public sealed record IceAnnouncementButton
{
    [JsonRequired, JsonPropertyName("text")] public IceLocalizedText Text { get; init; } = new();
    [JsonRequired, JsonPropertyName("action")] public IceAnnouncementAction Action { get; init; } = new();
}

public sealed record IceAnnouncement
{
    [JsonRequired, JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonRequired, JsonPropertyName("revision")] public int Revision { get; init; } = 1;
    [JsonRequired, JsonPropertyName("publishedAt")] public DateTimeOffset PublishedAt { get; init; }
    [JsonPropertyName("expiresAt")] public DateTimeOffset? ExpiresAt { get; init; }
    [JsonRequired, JsonPropertyName("title")] public IceLocalizedText Title { get; init; } = new();
    [JsonRequired, JsonPropertyName("body")] public IceLocalizedText Body { get; init; } = new();
    [JsonPropertyName("flavors")] public List<string> Flavors { get; init; } = [];
    [JsonPropertyName("rids")] public List<string> Rids { get; init; } = [];
    [JsonPropertyName("actions")] public List<IceAnnouncementButton> Actions { get; init; } = [];

    public bool Matches(string flavor, string rid, DateTimeOffset now) => PublishedAt <= now
        && (ExpiresAt is null || ExpiresAt > now)
        && (Flavors.Count == 0 || Flavors.Contains(flavor, StringComparer.Ordinal))
        && (Rids.Count == 0 || Rids.Contains(rid, StringComparer.Ordinal));

    public IReadOnlyList<IceAnnouncementButton> GetAvailableActions(IIceFeatureNavigator? navigator) =>
        Actions.Where(button => button.Action.IsAvailable(navigator)).ToArray();

    public string ReceiptId(string sourceNamespace) => $"{sourceNamespace}/{Id}/{Revision}";
}

public sealed record IceAnnouncementDocument
{
    [JsonRequired, JsonPropertyName("schemaVersion")] public int SchemaVersion { get; init; } = 1;
    [JsonRequired, JsonPropertyName("brandId")] public string BrandId { get; init; } = IceBrandProfile.Id;
    [JsonRequired, JsonPropertyName("repository")] public string Repository { get; init; } = IceBrandProfile.DefaultRepository;
    [JsonRequired, JsonPropertyName("announcements")] public List<IceAnnouncement> Announcements { get; init; } = [];

    public static IceAnnouncementDocument Parse(string json, string repository)
    {
        RejectDuplicateProperties(json);
        var document = JsonSerializer.Deserialize<IceAnnouncementDocument>(json, JsonOptions)
            ?? throw new JsonException("Announcement document is empty.");
        document.Validate(repository);
        return document;
    }

    public void Validate(string repository)
    {
        if (SchemaVersion != 1 || BrandId != IceBrandProfile.Id || Repository != repository || Announcements is null || Announcements.Count > 100)
            throw new JsonException("Announcement identity, schema or item count is invalid.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in Announcements)
        {
            if (item is null || string.IsNullOrEmpty(item.Id) || !Regex.IsMatch(item.Id, @"\A[a-zA-Z0-9][a-zA-Z0-9_.-]{0,95}\z") || !ids.Add(item.Id)
                || item.Revision < 1 || item.PublishedAt == default || item.ExpiresAt <= item.PublishedAt
                || item.Title is null || item.Body is null || item.Actions is null || item.Flavors is null || item.Rids is null
                || item.Actions.Count > 2 || item.Rids.Any(value => value is null || !Regex.IsMatch(value, @"\A(win|linux|osx)-(x64|arm64)\z"))
                || item.Flavors.Any(value => value is not ("full" or "lite")))
                throw new JsonException("Invalid announcement item.");
            item.Title.Validate("title");
            item.Body.Validate("body");
            foreach (var button in item.Actions)
            {
                if (button?.Text is null || button.Action is null) throw new JsonException("Invalid announcement button.");
                button.Text.Validate("action.text");
                if (!button.Action.IsValid) throw new JsonException("Invalid typed announcement action.");
            }
        }
    }

    internal static void RejectDuplicateProperties(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        Visit(document.RootElement);
        static void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw new JsonException("Duplicate Ice operations property: " + property.Name);
                    Visit(property.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (var item in element.EnumerateArray()) Visit(item);
        }
    }

    internal static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16
    };
}
