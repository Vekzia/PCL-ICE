using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.App.Configuration;
using PCL.Core.App.Configuration.Storage;
using PCL.Core.Minecraft.Profile.Models;

namespace PCL.Core.Test.Minecraft;

[TestClass]
[DoNotParallelize]
public sealed class AccountVaultViewModelTest
{
    private ConfigItem<bool> _hint = null!;
    private FieldInfo _hintProviderField = null!;
    private object? _previousHintProvider;
    private FileConfigStorage _hintStorage = null!;

    [TestInitialize]
    public void InitializeHintConfiguration()
    {
        // The app normally initializes configuration before opening an account page.
        // Keep this view-model fixture independent of lifecycle and on-disk settings.
        _ = ConfigService.GetDeclaredItems();
        _hint = ConfigService.GetConfigItem<bool>("HintProfileSelect");
        _hintProviderField = typeof(ConfigItem<bool>).GetField("<_Provider>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!;
        _previousHintProvider = _hintProviderField.GetValue(_hint);
        _hintStorage = new FileConfigStorage(new MemoryFileProvider("account-vault-ui-hint")) { PolicySource = ConfigSource.Shared };
        _hintProviderField.SetValue(_hint, _hintStorage);
        _hint.InvalidateCache();
    }

    [TestCleanup]
    public void RestoreHintConfiguration()
    {
        _hintProviderField.SetValue(_hint, _previousHintProvider);
        _hint.InvalidateCache();
        _hintStorage.Stop();
    }

    [TestMethod]
    public async Task PassiveLockedReloadNeverPromptsOrShowsEmptyAccountCreation()
    {
        var prompts = 0;
        var reads = 0;
        var vm = new PageLoginProfileViewModel(_ => { prompts++; return Task.FromResult(false); }, () => false,
            _ => { reads++; return Task.FromResult<IReadOnlyList<McProfile>>([]); });
        await vm.RefreshVaultStateAsync();
        Assert.AreEqual(0, prompts);
        Assert.AreEqual(0, reads);
        Assert.IsTrue(vm.IsVaultLocked);
        Assert.IsFalse(vm.CanCreateProfile);
        Assert.IsFalse(vm.ShowCreateHint);
        Assert.IsFalse(vm.ShowMicrosoftHint);
        await vm.ReloadAsync();
        await vm.CreateProfileAsync();
        Assert.AreEqual(2, prompts);
        Assert.AreEqual(0, reads);
        Assert.IsFalse(vm.CanCreateProfile);
    }

    [TestMethod]
    public async Task UnlockButtonLoadsExistingAccountsThenLockClearsThemWithoutPrompt()
    {
        var unlocked = false;
        var prompts = 0;
        var vm = new PageLoginProfileViewModel(_ => { prompts++; unlocked = true; return Task.FromResult(true); }, () => unlocked,
            _ => Task.FromResult<IReadOnlyList<McProfile>>([new() { ProfileId = "synthetic", ProfileType = ProfileType.Offline, UserName = "Synthetic", Uuid = "0123456789abcdef0123456789abcdef" }]));
        Exception? loadFailure = null;
        var previousLogHandler = LauncherCommon.UiLogHandler;
        LauncherCommon.UiLogHandler = (ex, _, _, _, _) => loadFailure = ex;
        try { await vm.UnlockVaultCommand.ExecuteAsync(null); }
        finally { LauncherCommon.UiLogHandler = previousLogHandler; }
        Assert.IsFalse(vm.IsVaultLocked, loadFailure?.ToString());
        Assert.AreEqual(1, vm.Profiles.Count);
        Assert.IsTrue(vm.CanCreateProfile);
        unlocked = false;
        await vm.RefreshVaultStateAsync();
        Assert.IsTrue(vm.IsVaultLocked);
        Assert.AreEqual(0, vm.Profiles.Count);
        Assert.AreEqual(1, prompts);
        Assert.IsFalse(vm.ShowCreateHint);
    }

    [TestMethod]
    public async Task EmptyUnlockedAccountsAllowIndependentCreationWithoutMicrosoftPrerequisiteHint()
    {
        var vm = new PageLoginProfileViewModel(_ => throw new AssertFailedException(), () => true,
            _ => Task.FromResult<IReadOnlyList<McProfile>>([]));
        await vm.RefreshVaultStateAsync();
        Assert.IsFalse(vm.IsVaultLocked);
        Assert.IsFalse(vm.IsProfileLoadFailed);
        Assert.IsTrue(vm.CanCreateProfile);
        Assert.IsTrue(vm.ShowCreateHint);
        Assert.IsFalse(vm.ShowMicrosoftHint);
        Assert.AreEqual(0, vm.Profiles.Count);
    }

    [TestMethod]
    public async Task DetachOrRelockDiscardsPendingAccountRead()
    {
        foreach (var relock in new[] { false, true })
        {
            var unlocked = true;
            var completion = new TaskCompletionSource<IReadOnlyList<McProfile>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var vm = new PageLoginProfileViewModel(_ => throw new AssertFailedException(), () => unlocked, _ => completion.Task);
            var pending = vm.RefreshVaultStateAsync();
            if (relock) { unlocked = false; await vm.RefreshVaultStateAsync(); }
            else vm.CancelReload();
            completion.SetResult([new() { ProfileId = "late", UserName = "Late", Uuid = "late" }]);
            await pending;
            Assert.AreEqual(0, vm.Profiles.Count);
            Assert.IsFalse(vm.IsReloading);
            if (relock) Assert.IsTrue(vm.IsVaultLocked);
        }
    }
}
