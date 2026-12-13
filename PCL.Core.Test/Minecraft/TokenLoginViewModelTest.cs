using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.Minecraft.Profile.Authentication;
using PCL.Core.Minecraft.Profile.Models;

namespace PCL.Core.Test.Minecraft;

[TestClass]
public sealed class TokenLoginViewModelTest
{
    private static AuthenticationResult Preview() => new()
    { ProfileType = ProfileType.Microsoft, UserName = "Synthetic", Uuid = "synthetic-id", AccessToken = "synthetic-at", RefreshCapability = RefreshCapability.None };

    [TestMethod]
    public async Task ValidationOnlyPreviewsAndConfirmationIsOnlyWrite()
    {
        var writes = 0;
        TokenImportRequest? captured = null;
        var vm = new PageLoginMsViewModel((request, _) => { captured = request; return Task.FromResult(Preview()); },
            _ => Task.FromResult(true), _ => writes++);
        vm.TokenTypeIndex = (int)TokenImportType.MicrosoftRefreshToken;
        vm.TokenClientId = "synthetic-client";
        vm.TokenValue = "synthetic-rt";
        await vm.ValidateTokenCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.HasTokenPreview);
        Assert.IsFalse(vm.IsTokenValidating);
        Assert.AreEqual(0, writes);
        Assert.AreEqual(TokenImportType.MicrosoftRefreshToken, captured!.Type);
        Assert.AreEqual("synthetic-client", captured.ClientId);
        await vm.ConfirmTokenCommand.ExecuteAsync(null);
        Assert.AreEqual(1, writes);
        Assert.IsFalse(vm.HasTokenPreview);
        Assert.AreEqual(string.Empty, vm.TokenValue);
        await vm.ConfirmTokenCommand.ExecuteAsync(null);
        Assert.AreEqual(1, writes);
    }

    [TestMethod]
    public async Task CancelOrLeaveDiscardsLateSuccessfulValidation()
    {
        foreach (var leave in new[] { false, true })
        {
            var completion = new TaskCompletionSource<AuthenticationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var vm = new PageLoginMsViewModel((_, _) => completion.Task, _ => Task.FromResult(true), _ => Assert.Fail("Canceled preview was saved"));
            vm.TokenValue = "synthetic-at";
            var pending = vm.ValidateTokenCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.IsTokenValidating);
            if (leave) vm.ClearTokenForm(); else vm.CancelTokenValidationCommand.Execute(null);
            completion.SetResult(Preview());
            await pending;
            Assert.IsFalse(vm.HasTokenPreview);
            Assert.IsFalse(vm.IsTokenValidating);
            await vm.ConfirmTokenCommand.ExecuteAsync(null);
        }
    }

    [TestMethod]
    public async Task InputChangeDuringValidationDiscardsLatePreview()
    {
        var completion = new TaskCompletionSource<AuthenticationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = new PageLoginMsViewModel((_, _) => completion.Task, _ => Task.FromResult(true), _ => Assert.Fail("Stale result saved"));
        vm.TokenValue = "synthetic-first";
        var pending = vm.ValidateTokenCommand.ExecuteAsync(null);
        vm.TokenValue = "synthetic-second";
        completion.SetResult(Preview());
        await pending;
        Assert.IsFalse(vm.HasTokenPreview);
        await vm.ConfirmTokenCommand.ExecuteAsync(null);
    }

    [TestMethod]
    public async Task ChangedInputInvalidatesPreviewAndUnlockCancellationNeverCallsValidator()
    {
        var unlocked = true;
        var calls = 0;
        var vm = new PageLoginMsViewModel((_, _) => { calls++; return Task.FromResult(Preview()); }, _ => Task.FromResult(unlocked), _ => Assert.Fail("Unexpected write"));
        vm.TokenValue = "synthetic-at";
        await vm.ValidateTokenCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.HasTokenPreview);
        vm.TokenClientId = "different-client";
        Assert.IsFalse(vm.HasTokenPreview);
        await vm.ConfirmTokenCommand.ExecuteAsync(null);
        unlocked = false;
        await vm.ValidateTokenCommand.ExecuteAsync(null);
        Assert.AreEqual(1, calls);
        Assert.IsFalse(vm.HasTokenPreview);
    }
}
