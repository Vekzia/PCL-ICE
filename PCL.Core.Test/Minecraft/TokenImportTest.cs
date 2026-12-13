using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.Minecraft.IdentityModel;
using PCL.Core.Minecraft.IdentityModel.OAuth;
using PCL.Core.Minecraft.Profile;
using PCL.Core.Minecraft.Profile.Authentication;
using PCL.Core.Minecraft.Profile.Models;

namespace PCL.Core.Test.Minecraft;

[TestClass]
public sealed class TokenImportTest
{
    private const string Entitlements = "{\"items\":[{\"name\":\"game_minecraft\"}]}";
    private const string Profile = "{\"id\":\"0123456789abcdef0123456789abcdef\",\"name\":\"SyntheticPlayer\"}";

    [TestMethod]
    public async Task MinecraftAccessTokenChecksOwnershipAndProfileWithoutOAuth()
    {
        var calls = new List<string>();
        using var http = Client((request, _) =>
        {
            calls.Add(request.RequestUri!.AbsolutePath);
            Assert.AreEqual("synthetic_mc_at", request.Headers.Authorization!.Parameter);
            return Task.FromResult(Json(request.RequestUri.AbsolutePath.Contains("entitlements") ? Entitlements : Profile));
        });
        var service = new TokenImportService(() => http, new Exchanger(), _ => throw new AssertFailedException("OAuth called for MC AT"));
        var result = await service.ValidateAsync(new() { Type = TokenImportType.MinecraftAccessToken, Token = "synthetic_mc_at" }, default);
        Assert.AreEqual(2, calls.Count);
        Assert.AreEqual("SyntheticPlayer", result.UserName);
        Assert.AreEqual(CredentialOrigin.ImportedMinecraftAt, result.CredentialOrigin);
        Assert.AreEqual(RefreshCapability.None, result.RefreshCapability);
        Assert.IsNull(result.ExpiresAt);
        Assert.AreEqual(string.Empty, result.RefreshToken);
    }

    [TestMethod]
    public async Task MicrosoftAccessTokenExchangesDirectlyAndNeverCallsOAuth()
    {
        var exchanger = new Exchanger();
        var service = new TokenImportService(() => throw new AssertFailedException("MC validation HTTP unexpectedly called"), exchanger,
            _ => throw new AssertFailedException("OAuth called for MS AT"));
        var result = await service.ValidateAsync(new() { Type = TokenImportType.MicrosoftAccessToken, Token = "synthetic_ms_at" }, default);
        Assert.AreEqual("synthetic_ms_at", exchanger.Last!.AccessToken);
        Assert.AreEqual(RefreshCapability.None, result.RefreshCapability);
        Assert.AreEqual(CredentialOrigin.ImportedMicrosoftAt, result.CredentialOrigin);
        Assert.AreEqual(string.Empty, result.RefreshToken);
    }

    [TestMethod]
    public async Task RefreshImportUsesCorrespondingClientAndPreservesOrRotatesRefreshToken()
    {
        foreach (var rotated in new string?[] { null, "", "synthetic_rotated_rt" })
        {
            var oauth = new OAuth { Result = new() { AccessToken = "synthetic_new_ms_at", RefreshToken = rotated, TokenType = "Bearer", ExpiresIn = 3600 } };
            string? clientId = null;
            var service = new TokenImportService(() => throw new AssertFailedException(), new Exchanger(), id => { clientId = id; return oauth; });
            var result = await service.ValidateAsync(new() { Type = TokenImportType.MicrosoftRefreshToken, Token = "synthetic_old_rt", ClientId = "synthetic_client_2" }, default);
            Assert.AreEqual("synthetic_client_2", clientId);
            Assert.AreEqual("synthetic_old_rt", oauth.Last!.RefreshToken);
            Assert.AreEqual(string.IsNullOrEmpty(rotated) ? "synthetic_old_rt" : rotated, result.RefreshToken);
            Assert.AreEqual("synthetic_client_2", result.OAuthClientMetadata!.ClientId);
            Assert.AreEqual(MicrosoftProvider.Authority, result.OAuthClientMetadata.Authority);
            Assert.AreEqual(RefreshCapability.RefreshToken, result.RefreshCapability);
        }
    }

    [TestMethod]
    public async Task RefreshImportRequiresClientIdBeforeAnyNetworkCall()
    {
        var service = new TokenImportService(() => throw new AssertFailedException(), new Exchanger(), _ => throw new AssertFailedException());
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => service.ValidateAsync(new() { Type = TokenImportType.MicrosoftRefreshToken, Token = "synthetic_rt" }, default));
    }

    [TestMethod]
    public async Task OwnershipUnauthorizedNetworkAndCancellationRemainDistinct()
    {
        using var noOwnership = Client((_, _) => Task.FromResult(Json("{\"items\":[]}")));
        var service = new TokenImportService(() => noOwnership, new Exchanger(), _ => new OAuth());
        var error = await Assert.ThrowsExactlyAsync<IdentityModelAuthenticationException>(() => service.ValidateAsync(new() { Token = "synthetic_mc_at" }, default));
        Assert.AreEqual("minecraft_not_owned", error.Error);
        using var denied = Client((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("synthetic_secret_body") }));
        service = new TokenImportService(() => denied, new Exchanger(), _ => new OAuth());
        error = await Assert.ThrowsExactlyAsync<IdentityModelAuthenticationException>(() => service.ValidateAsync(new() { Token = "synthetic_mc_at" }, default));
        Assert.AreEqual("reimport_required", error.Error);
        Assert.IsFalse(error.ToString().Contains("synthetic_secret_body", StringComparison.Ordinal));
        using var offline = Client((_, _) => throw new HttpRequestException("synthetic network failure"));
        service = new TokenImportService(() => offline, new Exchanger(), _ => new OAuth());
        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => service.ValidateAsync(new() { Token = "synthetic_mc_at" }, default));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => service.ValidateAsync(new() { Token = "synthetic_mc_at" }, cts.Token));
    }

    [TestMethod]
    public async Task OAuthHttpClientKeepsConsumerAuthorityAndClientId()
    {
        using var http = Client(async (request, ct) =>
        {
            Assert.AreEqual(MicrosoftProvider.Authority + "token", request.RequestUri!.ToString());
            var form = await request.Content!.ReadAsStringAsync(ct);
            StringAssert.Contains(form, "client_id=synthetic-client");
            StringAssert.Contains(form, "refresh_token=synthetic-rt");
            return Json("{\"access_token\":\"synthetic-at\",\"token_type\":\"Bearer\",\"expires_in\":3600}");
        });
        var result = await new RefreshTokenCommand(MicrosoftProvider.CreateOAuthClient("synthetic-client", () => http), "synthetic-rt", ["XboxLive.signin"])
            .ExecuteAsync(default);
        Assert.AreEqual("synthetic-rt", result.RefreshToken);
    }

    [TestMethod]
    public async Task ProviderAcceptsOAuthResultAndAccessOnlyNeverRefreshes()
    {
        var oauth = new OAuth();
        var exchanger = new Exchanger();
        var provider = new MicrosoftProvider(oauth, () => throw new AssertFailedException(), exchanger, MicrosoftProvider.Metadata("synthetic-client"));
        var result = await provider.AuthenticateAsync(new() { OAuthResult = new() { AccessToken = "synthetic_supplied", RefreshToken = "synthetic_rt" } }, default);
        Assert.AreEqual("synthetic_supplied", exchanger.Last!.AccessToken);
        Assert.AreEqual(0, oauth.Calls);
        Assert.AreEqual("synthetic_rt", result.RefreshToken);
        var error = await Assert.ThrowsExactlyAsync<IdentityModelAuthenticationException>(() => provider.RefreshAsync(new McProfile
            { CredentialOrigin = CredentialOrigin.ImportedMinecraftAt, RefreshCapability = RefreshCapability.None, AccessToken = "synthetic_mc_at" }, default));
        Assert.AreEqual("reimport_required", error.Error);
        Assert.AreEqual(0, oauth.Calls);
    }

    [TestMethod]
    public async Task OAuthErrorsStopBeforeMinecraftExchangeAndImportedRefreshNeedsReimport()
    {
        var oauth = new OAuth { Result = new AuthorizeResult { Error = "invalid_grant", ErrorDescription = "synthetic rejection" } };
        var exchanger = new Exchanger();
        var service = new TokenImportService(() => throw new AssertFailedException(), exchanger, _ => oauth);
        var error = await Assert.ThrowsExactlyAsync<IdentityModelAuthenticationException>(() => service.ValidateAsync(new()
            { Type = TokenImportType.MicrosoftRefreshToken, Token = "synthetic-rt", ClientId = "synthetic-client" }, default));
        Assert.AreEqual("invalid_grant", error.Error);
        Assert.IsNull(exchanger.Last);
        var provider = new MicrosoftProvider(oauth, () => throw new AssertFailedException(), exchanger);
        error = await Assert.ThrowsExactlyAsync<IdentityModelAuthenticationException>(() => provider.RefreshAsync(new McProfile
            { CredentialOrigin = CredentialOrigin.ImportedMicrosoftRt, RefreshToken = "synthetic-rt" }, default));
        Assert.AreEqual("reimport_required", error.Error);
    }

    [TestMethod]
    public void CredentialMetadataCloneAndJsonPreserveAndLegacyInfers()
    {
        var original = new McProfile { RefreshToken = "synthetic_rt", CredentialOrigin = CredentialOrigin.ImportedMicrosoftRt,
            RefreshCapability = RefreshCapability.RefreshToken, OAuthClientMetadata = MicrosoftProvider.Metadata("synthetic-client") };
        var clone = original.Clone();
        Assert.AreNotSame(original.OAuthClientMetadata, clone.OAuthClientMetadata);
        Assert.AreNotSame(original.OAuthClientMetadata!.Scopes, clone.OAuthClientMetadata!.Scopes);
        var restored = JsonSerializer.Deserialize<McProfile>(JsonSerializer.Serialize(original))!;
        Assert.AreEqual(original.CredentialOrigin, restored.CredentialOrigin);
        Assert.AreEqual(original.RefreshCapability, restored.EffectiveRefreshCapability);
        Assert.AreEqual("synthetic-client", restored.OAuthClientMetadata!.ClientId);
        Assert.AreEqual(RefreshCapability.RefreshToken, JsonSerializer.Deserialize<McProfile>("{\"refreshToken\":\"synthetic_rt\"}")!.EffectiveRefreshCapability);
        Assert.AreEqual(RefreshCapability.None, JsonSerializer.Deserialize<McProfile>("{}")!.EffectiveRefreshCapability);
        Assert.IsTrue(AccountPolicy.CanCreateOffline);
        Assert.IsTrue(AccountPolicy.CanCreateThirdParty);
        var result = new AuthenticationResult { ProfileType = ProfileType.Microsoft, UserName = "Synthetic", Uuid = "id", AccessToken = "synthetic-at",
            CredentialOrigin = original.CredentialOrigin, RefreshCapability = original.RefreshCapability, OAuthClientMetadata = original.OAuthClientMetadata };
        Assert.IsFalse(result.ToString().Contains("synthetic-at", StringComparison.Ordinal));
        Assert.IsFalse(new TokenImportRequest { Token = "synthetic-private" }.ToString().Contains("synthetic-private", StringComparison.Ordinal));
        Assert.AreEqual(result.CredentialOrigin, JsonSerializer.Deserialize<AuthenticationResult>(JsonSerializer.Serialize(result))!.CredentialOrigin);
    }

    [TestMethod]
    public void OfflineAndThirdPartyCreationIgnoreCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        var previousUi = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "zh-CN", "zh-TW", "en-NZ", "en-US", "de-DE" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                Assert.IsTrue(AccountPolicy.CanCreateOffline);
                Assert.IsTrue(AccountPolicy.CanCreateThirdParty);
            }
        }
        finally { CultureInfo.CurrentCulture = previous; CultureInfo.CurrentUICulture = previousUi; }
    }

    [TestMethod]
    public void UnloadDropsCredentialsAndRequiresReload()
    {
        var profiles = new ProfileManagement<McProfile>();
        profiles.LoadFromString("{\"lastUsed\":-1,\"profiles\":[]}");
        profiles.Add(new McProfile { ProfileId = "synthetic", AccessToken = "synthetic-at" }, true);
        profiles.Unload();
        Assert.IsFalse(profiles.IsLoaded);
        Assert.IsNull(profiles.Current);
        Assert.AreEqual(0, profiles.GetAll().Count);
        Assert.ThrowsExactly<InvalidOperationException>(() => profiles.Serialize());
        profiles.LoadFromString("{\"lastUsed\":-1,\"profiles\":[]}");
        Assert.IsTrue(profiles.IsLoaded);
    }

    [TestMethod]
    public async Task SingleFlightSharesResultAndRemovesCompletedOrFailedOperations()
    {
        var coordinator = new ProfileAuthenticationCoordinator<int>();
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Task<int> Operation() { Interlocked.Increment(ref calls); return gate.Task; }
        var pending = Enumerable.Range(0, 20).Select(_ => coordinator.RunAsync("profile", Operation, default)).ToArray();
        Assert.AreEqual(1, calls);
        gate.SetResult(42);
        foreach (var result in await Task.WhenAll(pending)) Assert.AreEqual(42, result);
        var next = await coordinator.RunAsync("other-profile", () => Task.FromResult(10), default);
        Assert.AreEqual(10, next);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => coordinator.RunAsync("failure", () => throw new InvalidOperationException(), default));
        Assert.AreEqual(20, await coordinator.RunAsync("failure", () => Task.FromResult(20), default));
    }

    [TestMethod]
    public async Task CancelingOneSingleFlightWaiterDoesNotCancelSharedResult()
    {
        var coordinator = new ProfileAuthenticationCoordinator<int>();
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = coordinator.RunAsync("profile", () => gate.Task, default);
        using var cts = new CancellationTokenSource();
        var second = coordinator.RunAsync("profile", () => throw new AssertFailedException(), cts.Token);
        cts.Cancel();
        await Assert.ThrowsExactlyAsync<TaskCanceledException>(async () => await second);
        gate.SetResult(42);
        Assert.AreEqual(42, await first);
    }

    private static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> callback) => new(new Handler(callback));
    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> callback) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => callback(request, cancellationToken);
    }
    private sealed class Exchanger : IMinecraftTokenExchanger
    {
        public AuthorizeResult? Last;
        public Task<AuthenticationResult> ExchangeAsync(AuthorizeResult microsoftToken, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Last = microsoftToken;
            return Task.FromResult(new AuthenticationResult { ProfileType = ProfileType.Microsoft, UserName = "SyntheticPlayer", Uuid = "synthetic-id", AccessToken = "synthetic_mc_at" });
        }
    }
    private sealed class OAuth : IOAuthClient
    {
        public AuthorizeResult Result = new() { AccessToken = "synthetic_ms_at", TokenType = "Bearer", ExpiresIn = 3600 };
        public AuthorizeResult? Last;
        public int Calls;
        public string GetAuthorizeUrl(string[] scopes, string state, Dictionary<string, string>? extData) => throw new AssertFailedException();
        public Task<AuthorizeResult?> AuthorizeWithCodeAsync(string code, CancellationToken token, Dictionary<string, string>? extData = null) => throw new AssertFailedException();
        public Task<DeviceCodeData?> GetCodePairAsync(string[] scopes, CancellationToken token, Dictionary<string, string>? extData = null) => throw new AssertFailedException();
        public Task<AuthorizeResult?> AuthorizeWithDeviceAsync(DeviceCodeData data, CancellationToken token, Dictionary<string, string>? extData = null) => throw new AssertFailedException();
        public Task<AuthorizeResult?> AuthorizeWithSilentAsync(AuthorizeResult data, CancellationToken token, Dictionary<string, string>? extData = null)
        { Calls++; Last = data; return Task.FromResult<AuthorizeResult?>(Result); }
    }
}
