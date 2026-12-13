using System;
using System.Threading;
using System.Threading.Tasks;
using PCL.Core.Minecraft.IdentityModel;
using PCL.Core.Minecraft.Profile.Models;

namespace PCL.Core.Minecraft.Profile.Authentication;

/// <summary>Microsoft profile credential lifetime and shared refresh decisions, independent of storage and UI.</summary>
internal sealed class MicrosoftProfileAuthenticationService(
    Func<McProfile, McProfile> readLatest,
    Func<AuthenticationRequest, McProfile?, CancellationToken, Task<IAuthenticateProvider>> providerFactory,
    Func<string, CancellationToken, Task<AuthenticationResult>> validateAccessToken,
    Func<AuthenticationResult, McProfile?, McProfile> apply)
{
    private readonly ProfileAuthenticationCoordinator<McProfile> _inFlight = new();

    public Task<McProfile> AuthenticateAsync(AuthenticationRequest request, McProfile? existing, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (existing is null) return AuthenticateCoreAsync(request, null, ct);
        // A supplied interactive result must not join an unrelated credential refresh.
        if (request.OAuthResult is not null) return AuthenticateCoreAsync(request, readLatest(existing), ct);
        var key = string.IsNullOrEmpty(existing.ProfileId) ? $"Microsoft:{existing.Uuid}" : existing.ProfileId;
        return _inFlight.RunAsync(key, async () =>
        {
            var latest = readLatest(existing);
            if (request.OAuthResult is null && request.ForceRefresh && latest.AccessToken != existing.AccessToken &&
                latest.ExpiresAt is not null && !latest.IsExpired && !string.IsNullOrWhiteSpace(latest.AccessToken))
                return latest;
            return await AuthenticateCoreAsync(request, latest, ct).ConfigureAwait(false);
        }, ct);
    }

    private async Task<McProfile> AuthenticateCoreAsync(AuthenticationRequest request, McProfile? profile, CancellationToken ct)
    {
        if (profile is not null && request.OAuthResult is null)
        {
            if (profile.EffectiveRefreshCapability != RefreshCapability.RefreshToken)
            {
                if (profile.IsExpired || string.IsNullOrWhiteSpace(profile.AccessToken)) throw Reimport();
                var validated = await validateAccessToken(profile.AccessToken, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (!string.Equals(validated.Uuid, profile.Uuid, StringComparison.OrdinalIgnoreCase)) throw Reimport();
                return profile;
            }
            if (!request.ForceRefresh && profile.ExpiresAt is not null && !profile.IsExpired && !string.IsNullOrWhiteSpace(profile.AccessToken))
                return profile;
        }

        var provider = await providerFactory(request, profile, ct).ConfigureAwait(false);
        AuthenticationResult? result = null;
        if (profile is not null && request.OAuthResult is null)
        {
            try { result = await provider.RefreshAsync(profile, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw; }
            catch (IdentityModelAuthenticationException ex)
            {
                if (ex.Error == "reimport_required" || ex.Error?.StartsWith("xsts_", StringComparison.OrdinalIgnoreCase) == true) throw;
                if (string.Equals(ex.Error, "invalid_grant", StringComparison.OrdinalIgnoreCase))
                {
                    if (profile.CredentialOrigin != CredentialOrigin.Interactive) throw Reimport();
                    if (request.AuthorizationPrompt is null && request.DeviceCodeHandler is null) throw;
                }
                else
                {
                    // Explicit user choice may permit cached offline use; credentials remain untouched.
                    if (request.RefreshFailureHandler is not null && await request.RefreshFailureHandler(ex, ct).ConfigureAwait(false)) return profile;
                    throw;
                }
            }
            catch (Exception ex)
            {
                if (request.RefreshFailureHandler is not null && await request.RefreshFailureHandler(ex, ct).ConfigureAwait(false)) return profile;
                throw;
            }
        }
        result ??= await provider.AuthenticateAsync(request with { RefreshToken = profile is null ? request.RefreshToken : null }, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return apply(result, profile);
    }

    private static IdentityModelAuthenticationException Reimport() => new("reimport_required", "The imported credential expired. Import a new token.");
}
