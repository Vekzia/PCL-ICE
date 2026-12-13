using System.Text.Json.Serialization;

namespace PCL.Core.Minecraft.Profile.Models;

public enum CredentialOrigin
{
    Interactive,
    ImportedMinecraftAt,
    ImportedMicrosoftAt,
    ImportedMicrosoftRt
}

public enum RefreshCapability
{
    Unknown,
    None,
    RefreshToken
}

/// <summary>Non-secret OAuth registration information; never infer a client from a token.</summary>
public sealed record OAuthClientMetadata
{
    [JsonPropertyName("clientId")] public string ClientId { get; init; } = string.Empty;
    [JsonPropertyName("authority")] public string Authority { get; init; } = string.Empty;
    [JsonPropertyName("scopes")] public string[] Scopes { get; init; } = [];
    public OAuthClientMetadata Copy() => this with { Scopes = (string[])Scopes.Clone() };
}
