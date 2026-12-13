using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PCL.Core.IO.Net;
using PCL.Core.Minecraft.IdentityModel;
using PCL.Core.Minecraft.IdentityModel.OAuth;
using PCL.Core.Minecraft.Profile.Models;

namespace PCL.Core.Minecraft.Profile.Authentication;

public enum TokenImportType { MinecraftAccessToken, MicrosoftAccessToken, MicrosoftRefreshToken }

public sealed record TokenImportRequest
{
    public override string ToString() => $"TokenImportRequest {{ Type = {Type} }}";
    public TokenImportType Type { get; init; }
    public required string Token { get; init; }
    public string? ClientId { get; init; }
}

/// <summary>Validates a credential and returns a preview. This service never writes profiles.</summary>
public sealed class TokenImportService
{
    private readonly Func<HttpClient> _http;
    private readonly IMinecraftTokenExchanger _exchanger;
    private readonly Func<string, IOAuthClient> _oauth;

    public TokenImportService() : this(() => NetworkService.GetClient(NetworkService.Default),
        new XboxMinecraftTokenExchanger(), id => MicrosoftProvider.CreateOAuthClient(id)) { }

    public TokenImportService(Func<HttpClient> http, IMinecraftTokenExchanger exchanger, Func<string, IOAuthClient> oauth)
    {
        _http = http;
        _exchanger = exchanger;
        _oauth = oauth;
    }

    public async Task<AuthenticationResult> ValidateAsync(TokenImportRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Token);
        if (request.Token.Any(char.IsWhiteSpace))
            throw new IdentityModelAuthenticationException("invalid_token", "Paste only the token value.");
        if (!Enum.IsDefined(request.Type)) throw new ArgumentOutOfRangeException(nameof(request.Type));
        if (request.Type == TokenImportType.MinecraftAccessToken)
            return await ValidateMinecraftAccessTokenAsync(request.Token, ct).ConfigureAwait(false);

        AuthorizeResult oauth;
        OAuthClientMetadata? metadata = null;
        if (request.Type == TokenImportType.MicrosoftRefreshToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(request.ClientId);
            metadata = MicrosoftProvider.Metadata(request.ClientId);
            oauth = await new RefreshTokenCommand(_oauth(request.ClientId), request.Token, metadata.Scopes)
                .ExecuteAsync(ct).ConfigureAwait(false);
        }
        else
        {
            // An MS access token is not an OAuth refresh token; do not call the token endpoint.
            oauth = new AuthorizeResult { AccessToken = request.Token, TokenType = "Bearer" };
            if (!string.IsNullOrWhiteSpace(request.ClientId)) metadata = MicrosoftProvider.Metadata(request.ClientId);
        }
        AuthenticationResult result;
        try { result = await _exchanger.ExchangeAsync(oauth, ct).ConfigureAwait(false); }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new IdentityModelAuthenticationException("reimport_required", "The imported token expired. Import a new token.");
        }
        ct.ThrowIfCancellationRequested();
        return result with
        {
            CredentialOrigin = request.Type == TokenImportType.MicrosoftRefreshToken
                ? CredentialOrigin.ImportedMicrosoftRt : CredentialOrigin.ImportedMicrosoftAt,
            RefreshToken = request.Type == TokenImportType.MicrosoftRefreshToken ? oauth.RefreshToken ?? request.Token : string.Empty,
            RefreshCapability = request.Type == TokenImportType.MicrosoftRefreshToken ? RefreshCapability.RefreshToken : RefreshCapability.None,
            OAuthClientMetadata = metadata
        };
    }

    public async Task<AuthenticationResult> ValidateMinecraftAccessTokenAsync(string accessToken, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        using var entitlements = await GetAsync("entitlements/mcstore", accessToken, ct).ConfigureAwait(false);
        using var entitlementJson = await JsonDocument.ParseAsync(await entitlements.Content.ReadAsStreamAsync(ct), cancellationToken: ct).ConfigureAwait(false);
        if (!entitlementJson.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array ||
            !items.EnumerateArray().Any(item => item.TryGetProperty("name", out var name) && name.GetString() is "product_minecraft" or "game_minecraft"))
            throw new IdentityModelAuthenticationException("minecraft_not_owned", "The account does not own Minecraft Java Edition.");
        using var response = await GetAsync("minecraft/profile", accessToken, ct).ConfigureAwait(false);
        using var profile = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct).ConfigureAwait(false);
        var root = profile.RootElement;
        if (!root.TryGetProperty("id", out var id) || !root.TryGetProperty("name", out var nameElement) ||
            string.IsNullOrWhiteSpace(id.GetString()) || string.IsNullOrWhiteSpace(nameElement.GetString()))
            throw new IdentityModelAuthenticationException("invalid_profile", "Minecraft returned an incomplete profile.");
        return new AuthenticationResult
        {
            ProfileType = ProfileType.Microsoft, UserName = nameElement.GetString()!, Uuid = id.GetString()!,
            AccessToken = accessToken, ClientToken = id.GetString()!, TokenType = "Bearer", Provider = "microsoft",
            CredentialOrigin = CredentialOrigin.ImportedMinecraftAt, RefreshCapability = RefreshCapability.None,
            // A pasted token has no trusted lifetime. Revalidate whenever it is used.
            ExpiresAt = null, RawJson = root.GetRawText()
        };
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.minecraftservices.com/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var response = await _http().SendAsync(request, ct).ConfigureAwait(false);
        if (response.IsSuccessStatusCode) return response;
        var status = response.StatusCode;
        response.Dispose();
        if (status == HttpStatusCode.Unauthorized)
            throw new IdentityModelAuthenticationException("reimport_required", "The access token expired. Import a new token.");
        if (status == HttpStatusCode.NotFound && path == "minecraft/profile")
            throw new IdentityModelAuthenticationException("profile_not_created", "The account has no Minecraft Java profile.");
        throw new HttpRequestException($"Minecraft credential validation failed (HTTP {(int)status}).", null, status);
    }
}
