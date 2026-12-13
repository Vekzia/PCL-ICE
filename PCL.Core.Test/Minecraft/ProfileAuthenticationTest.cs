using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.Minecraft.IdentityModel;
using PCL.Core.Minecraft.IdentityModel.OAuth;
using PCL.Core.Minecraft.Profile.Authentication;
using PCL.Core.Minecraft.Profile.Models;

namespace PCL.Core.Test.Minecraft;

[TestClass]
public sealed class ProfileAuthenticationTest
{
    private static McProfile Profile(bool refreshable = true) => new()
    {
        ProfileId = "synthetic-profile", ProfileType = ProfileType.Microsoft, UserName = "Synthetic", Uuid = "synthetic-uuid",
        AccessToken = "synthetic-old-at", RefreshToken = refreshable ? "synthetic-old-rt" : "",
        CredentialOrigin = refreshable ? CredentialOrigin.ImportedMicrosoftRt : CredentialOrigin.ImportedMinecraftAt,
        RefreshCapability = refreshable ? RefreshCapability.RefreshToken : RefreshCapability.None,
        OAuthClientMetadata = MicrosoftProvider.Metadata("synthetic-client"), ExpiresAt = null
    };
    private static AuthenticationResult Result() => new()
    {
        ProfileType = ProfileType.Microsoft, UserName = "Synthetic", Uuid = "synthetic-uuid", AccessToken = "synthetic-new-at",
        RefreshToken = "synthetic-rotated-rt", RefreshCapability = RefreshCapability.RefreshToken,
        CredentialOrigin = CredentialOrigin.ImportedMicrosoftRt, OAuthClientMetadata = MicrosoftProvider.Metadata("synthetic-client"),
        ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
    };

    [TestMethod]
    public async Task UnknownLifetimeAccessOnlyValidatesEvenWhenCallerSuppliesInteractivePrompt()
    {
        var profile = Profile(false);
        var validations = 0;
        var service = new MicrosoftProfileAuthenticationService(p => p,
            (_, _, _) => throw new AssertFailedException("AT-only must not construct an OAuth provider"),
            (token, _) => { validations++; Assert.AreEqual(profile.AccessToken, token); return Task.FromResult(Result()); },
            (_, _) => throw new AssertFailedException("Validation must not persist"));
        var result = await service.AuthenticateAsync(new() { ForceRefresh = true, DeviceCodeHandler = (_, _) => throw new AssertFailedException() }, profile, default);
        Assert.AreSame(profile, result);
        Assert.AreEqual(1, validations);
        Assert.AreEqual("synthetic-old-at", profile.AccessToken);
    }

    [TestMethod]
    public async Task ExpiredAccessOnlyStopsBeforeHttpOrRefresh()
    {
        var profile = Profile(false);
        profile.ExpiresAt = DateTimeOffset.UtcNow.AddHours(-1);
        var service = new MicrosoftProfileAuthenticationService(p => p, (_, _, _) => throw new AssertFailedException(),
            (_, _) => throw new AssertFailedException(), (_, _) => throw new AssertFailedException());
        var error = await Assert.ThrowsExactlyAsync<IdentityModelAuthenticationException>(() => service.AuthenticateAsync(new(), profile, default));
        Assert.AreEqual("reimport_required", error.Error);
    }

    [TestMethod]
    public async Task AccessOnlyUnauthorizedAndNetworkFailureKeepStoredCredentials()
    {
        foreach (var failure in new Exception[] { new IdentityModelAuthenticationException("reimport_required", "expired"), new HttpRequestException("network") })
        {
            var profile = Profile(false);
            var service = new MicrosoftProfileAuthenticationService(p => p, (_, _, _) => throw new AssertFailedException(),
                (_, _) => Task.FromException<AuthenticationResult>(failure), (_, _) => throw new AssertFailedException());
            try { await service.AuthenticateAsync(new(), profile, default); Assert.Fail("Expected validation failure"); }
            catch (Exception actual) { Assert.AreSame(failure, actual); }
            Assert.AreEqual("synthetic-old-at", profile.AccessToken);
            Assert.AreEqual(string.Empty, profile.RefreshToken);
        }
    }

    [TestMethod]
    public async Task ConcurrentRefreshUsesLatestProfilePersistsRotationAndReusesNewTokenForStaleForceRefresh()
    {
        var old = Profile();
        var latest = old;
        var refresh = new TaskCompletionSource<AuthenticationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new Provider { Refresh = (_, _) => refresh.Task };
        var writes = 0;
        var service = new MicrosoftProfileAuthenticationService(_ => latest,
            (_, p, _) => { Assert.AreSame(latest, p); return Task.FromResult<IAuthenticateProvider>(provider); },
            (_, _) => throw new AssertFailedException(),
            (result, p) =>
            {
                writes++;
                var clone = p!.Clone(); clone.AccessToken = result.AccessToken; clone.RefreshToken = result.RefreshToken;
                clone.ExpiresAt = result.ExpiresAt; clone.OAuthClientMetadata = result.OAuthClientMetadata?.Copy();
                latest = clone; return clone;
            });
        var pending = Enumerable.Range(0, 16).Select(_ => service.AuthenticateAsync(new() { ForceRefresh = true }, old, default)).ToArray();
        Assert.AreEqual(1, provider.RefreshCalls);
        refresh.SetResult(Result());
        foreach (var result in await Task.WhenAll(pending)) Assert.AreSame(latest, result);
        Assert.AreEqual(1, writes);
        Assert.AreEqual("synthetic-rotated-rt", latest.RefreshToken);
        Assert.AreEqual("synthetic-client", latest.OAuthClientMetadata!.ClientId);
        var reused = await service.AuthenticateAsync(new() { ForceRefresh = true }, old, default);
        Assert.AreSame(latest, reused);
        Assert.AreEqual(1, provider.RefreshCalls);
        Assert.AreEqual(0, provider.LoginCalls);
    }

    [TestMethod]
    public async Task RefreshNetworkFailureDoesNotTriggerInteractiveLoginOrWrite()
    {
        var profile = Profile();
        var provider = new Provider { Refresh = (_, _) => throw new HttpRequestException("network") };
        var service = new MicrosoftProfileAuthenticationService(p => p, (_, _, _) => Task.FromResult<IAuthenticateProvider>(provider),
            (_, _) => throw new AssertFailedException(), (_, _) => throw new AssertFailedException());
        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => service.AuthenticateAsync(new() { ForceRefresh = true }, profile, default));
        Assert.AreEqual(0, provider.LoginCalls);
        Assert.AreEqual("synthetic-old-rt", profile.RefreshToken);
    }

    [TestMethod]
    public async Task CancelDuringExchangeNeverPersistsLateResult()
    {
        using var ct = new CancellationTokenSource();
        var provider = new Provider { Refresh = (_, _) => { ct.Cancel(); return Task.FromResult(Result()); } };
        var service = new MicrosoftProfileAuthenticationService(p => p, (_, _, _) => Task.FromResult<IAuthenticateProvider>(provider),
            (_, _) => throw new AssertFailedException(), (_, _) => throw new AssertFailedException("canceled result persisted"));
        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => service.AuthenticateAsync(new(), Profile(), ct.Token));
    }

    [TestMethod]
    public async Task ImportedInvalidGrantRequiresReimportAndDifferentProfileValidationIsRejected()
    {
        var provider = new Provider { Refresh = (_, _) => throw new IdentityModelAuthenticationException("invalid_grant", "synthetic") };
        var service = new MicrosoftProfileAuthenticationService(p => p, (_, _, _) => Task.FromResult<IAuthenticateProvider>(provider),
            (_, _) => Task.FromResult(Result() with { Uuid = "different-profile" }), (_, _) => throw new AssertFailedException("Unexpected credential write"));
        var error = await Assert.ThrowsExactlyAsync<IdentityModelAuthenticationException>(() => service.AuthenticateAsync(new() { ForceRefresh = true }, Profile(), default));
        Assert.AreEqual("reimport_required", error.Error);
        Assert.AreEqual(0, provider.LoginCalls);
        error = await Assert.ThrowsExactlyAsync<IdentityModelAuthenticationException>(() => service.AuthenticateAsync(new(), Profile(false), default));
        Assert.AreEqual("reimport_required", error.Error);
    }

    [TestMethod]
    public async Task SuppliedOAuthResultDoesNotJoinPendingRefresh()
    {
        var profile = Profile();
        var refresh = new TaskCompletionSource<AuthenticationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new Provider { Refresh = (_, _) => refresh.Task };
        var service = new MicrosoftProfileAuthenticationService(p => p, (_, _, _) => Task.FromResult<IAuthenticateProvider>(provider),
            (_, _) => throw new AssertFailedException(), (_, _) => profile);
        var pending = service.AuthenticateAsync(new() { ForceRefresh = true }, profile, default);
        try
        {
            var login = service.AuthenticateAsync(new() { OAuthResult = new() { AccessToken = "synthetic-interactive" } }, profile, default);
            Assert.IsTrue(login.IsCompletedSuccessfully);
            await login;
            Assert.AreEqual(1, provider.LoginCalls);
        }
        finally { refresh.SetResult(Result()); await pending; }
    }

    [TestMethod]
    public async Task SuppliedOAuthResultBypassesCachedAccessTokenAndRefresh()
    {
        var profile = Profile(); profile.ExpiresAt = DateTimeOffset.UtcNow.AddHours(1);
        var provider = new Provider();
        var service = new MicrosoftProfileAuthenticationService(p => p, (_, _, _) => Task.FromResult<IAuthenticateProvider>(provider),
            (_, _) => throw new AssertFailedException(), (_, _) => profile);
        await service.AuthenticateAsync(new() { OAuthResult = new AuthorizeResult { AccessToken = "supplied" } }, profile, default);
        Assert.AreEqual(0, provider.RefreshCalls);
        Assert.AreEqual(1, provider.LoginCalls);
    }

    private sealed class Provider : IAuthenticateProvider
    {
        public int RefreshCalls;
        public int LoginCalls;
        public Func<McProfile, CancellationToken, Task<AuthenticationResult>> Refresh = (_, _) => Task.FromResult(Result());
        public Task<AuthenticationResult> AuthenticateAsync(AuthenticationRequest request, CancellationToken token) { LoginCalls++; return Task.FromResult(Result()); }
        public Task<AuthenticationResult> RefreshAsync(McProfile profile, CancellationToken token) { RefreshCalls++; return Refresh(profile, token); }
        public Task<bool> ValidateAsync(McProfile profile, CancellationToken token) => throw new AssertFailedException();
    }
}
