using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using PCL.Core.App;
using PCL.Core.App.Localization;
using PCL.Core.IO.Net;
using PCL.Core.Minecraft.IdentityModel;
using PCL.Core.Minecraft.IdentityModel.OAuth;
using PCL.Core.Minecraft.Profile.Models;

namespace PCL.Core.Minecraft.Profile.Authentication;

/// <summary>Microsoft consumer OAuth and Minecraft credential exchange.</summary>
public sealed class MicrosoftProvider(
    IOAuthClient client,
    Func<IAuthorizationCodeReceiver> receiverFactory,
    IMinecraftTokenExchanger exchanger,
    OAuthClientMetadata? metadata = null,
    TokenImportService? validator = null) : IAuthenticateProvider
{
    public const string Authority = "https://login.microsoftonline.com/consumers/oauth2/v2.0/";
    private static readonly string[] _Scopes = ["XboxLive.signin", "offline_access"];

    public static OAuthClientMetadata Metadata(string clientId) => new()
    {
        ClientId = clientId, Authority = Authority, Scopes = (string[])_Scopes.Clone()
    };

    public static IOAuthClient CreateOAuthClient(string clientId, Func<HttpClient>? getClient = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        return new SimpleOAuthClient(new OAuthClientOptions
        {
            ClientId = clientId,
            Meta = new EndpointMeta
            {
                AuthorizeEndpoint = Authority + "authorize", DeviceEndpoint = Authority + "devicecode", TokenEndpoint = Authority + "token"
            },
            RedirectUri = string.Empty,
            GetClient = getClient ?? (() => NetworkService.GetClient(NetworkService.MicrosoftEntraId))
        });
    }

    public static MicrosoftProvider Create(string? clientId = null)
    {
        clientId = string.IsNullOrWhiteSpace(clientId) ? Secrets.MSOAuthClientId : clientId;
        if (string.IsNullOrWhiteSpace(clientId)) throw new InvalidOperationException("Microsoft OAuth client id is not configured.");
        return new MicrosoftProvider(CreateOAuthClient(clientId),
            () => new LoopbackAuthorizationCodeReceiver(Lang.Text("Launch.Account.LoginDialog.BrowserCompleted")),
            new XboxMinecraftTokenExchanger(), Metadata(clientId));
    }

    public async Task<AuthenticationResult> AuthenticateAsync(AuthenticationRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        token.ThrowIfCancellationRequested();
        var oauth = request.OAuthResult ?? await _CreateCommand(request).ExecuteAsync(token).ConfigureAwait(false);
        oauth.EnsureSuccess();
        var result = await exchanger.ExchangeAsync(oauth, token).ConfigureAwait(false);
        var refresh = string.IsNullOrWhiteSpace(oauth.RefreshToken) ? request.RefreshToken ?? string.Empty : oauth.RefreshToken;
        return result with
        {
            RefreshToken = refresh,
            RefreshCapability = string.IsNullOrWhiteSpace(refresh) ? RefreshCapability.None : RefreshCapability.RefreshToken,
            OAuthClientMetadata = metadata?.Copy() ?? (request.ClientId is { Length: > 0 } id ? Metadata(id) : null)
        };
    }

    public async Task<AuthenticationResult> RefreshAsync(McProfile profile, CancellationToken token)
    {
        if (profile.EffectiveRefreshCapability != RefreshCapability.RefreshToken || string.IsNullOrWhiteSpace(profile.RefreshToken))
            throw new IdentityModelAuthenticationException("reimport_required", "Import a new access token to sign in again.");
        AuthenticationResult result;
        try
        {
            var scopes = profile.OAuthClientMetadata?.Scopes is { Length: > 0 } savedScopes ? savedScopes : metadata?.Scopes ?? _Scopes;
            var oauth = await new RefreshTokenCommand(client, profile.RefreshToken, scopes).ExecuteAsync(token).ConfigureAwait(false);
            result = await AuthenticateAsync(new AuthenticationRequest { OAuthResult = oauth, RefreshToken = profile.RefreshToken }, token).ConfigureAwait(false);
        }
        catch (IdentityModelAuthenticationException ex) when (profile.CredentialOrigin == CredentialOrigin.ImportedMicrosoftRt && ex.Error == "invalid_grant")
        {
            throw new IdentityModelAuthenticationException("reimport_required", "The refresh token expired. Import a new token.");
        }
        return result with { CredentialOrigin = profile.CredentialOrigin, OAuthClientMetadata = profile.OAuthClientMetadata?.Copy() ?? result.OAuthClientMetadata };
    }

    public async Task<bool> ValidateAsync(McProfile profile, CancellationToken token)
    {
        if (profile.IsExpired || string.IsNullOrWhiteSpace(profile.AccessToken)) return false;
        var result = await (validator ?? new TokenImportService()).ValidateMinecraftAccessTokenAsync(profile.AccessToken, token).ConfigureAwait(false);
        return string.Equals(profile.Uuid, result.Uuid, StringComparison.OrdinalIgnoreCase);
    }

    private IOAuthTokenCommand _CreateCommand(AuthenticationRequest request) => request switch
    {
        { RefreshToken: { Length: > 0 } refreshToken } => new RefreshTokenCommand(client, refreshToken, metadata?.Scopes ?? _Scopes),
        { AuthorizationPrompt: { } prompt } => new AuthorizationCodeCommand(client, receiverFactory, prompt, _Scopes),
        { DeviceCodeHandler: { } handler } => new DeviceCodeCommand(client, handler, _Scopes),
        _ => throw new IdentityModelConfigurationException("Microsoft login requires a refresh token, an authorization prompt or a device code handler.")
    };
}
