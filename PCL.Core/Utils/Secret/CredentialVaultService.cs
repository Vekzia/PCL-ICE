using System;
using System.Threading;
using System.Threading.Tasks;
using PCL.Core.App;

namespace PCL.Core.Utils.Secret;

public enum CredentialVaultState { NotCreated, Locked, Unlocked }

/// <summary>Async interaction boundary; synchronous configuration providers never display UI.</summary>
public static class CredentialVaultService
{
    private static readonly Lazy<PasswordCredentialVault> Instance = new(() => new PasswordCredentialVault(Paths.Layout.VaultPath));
    private static readonly SemaphoreSlim Interaction = new(1, 1);
    public static PasswordCredentialVault Vault => Instance.Value;
    public static bool IsEnabled => Paths.Layout.IsPortable || Vault.Exists;
    public static bool IsUnlocked => !IsEnabled || Vault.IsUnlocked;
    public static CredentialVaultState State => !Vault.Exists ? CredentialVaultState.NotCreated : Vault.IsUnlocked ? CredentialVaultState.Unlocked : CredentialVaultState.Locked;
    public static event EventHandler? StateChanged;
    public static event EventHandler? Locking;
    public static Func<CancellationToken, Task<bool>>? RequestUnlockAsync { get; set; }
    public static void ThrowIfLocked() { if (!IsUnlocked) throw new CredentialVaultLockedException(); }
    public static async Task CreateAsync(string password, CancellationToken ct = default)
    {
        await Task.Run(() => { ct.ThrowIfCancellationRequested(); Vault.Create(password); }, ct).ConfigureAwait(false);
        StateChanged?.Invoke(null, EventArgs.Empty);
    }
    public static async Task<bool> UnlockAsync(string password, CancellationToken ct = default)
    {
        if (Vault.IsUnlocked) return true;
        var result = await Task.Run(() => { ct.ThrowIfCancellationRequested(); return Vault.Unlock(password); }, ct).ConfigureAwait(false);
        StateChanged?.Invoke(null, EventArgs.Empty);
        return result;
    }
    public static async Task ChangePasswordAsync(string oldPassword, string newPassword, CancellationToken ct = default)
    {
        await Task.Run(() => { ct.ThrowIfCancellationRequested(); Vault.ChangePassword(oldPassword, newPassword); }, ct).ConfigureAwait(false);
        StateChanged?.Invoke(null, EventArgs.Empty);
    }
    public static Task LockAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Locking?.Invoke(null, EventArgs.Empty);
        Vault.Lock();
        StateChanged?.Invoke(null, EventArgs.Empty);
        return Task.CompletedTask;
    }
    public static async Task<bool> EnsureUnlockedAsync(CancellationToken ct = default)
    {
        if (IsUnlocked) return true;
        await Interaction.WaitAsync(ct).ConfigureAwait(false);
        try { return IsUnlocked || RequestUnlockAsync is { } request && await request(ct).ConfigureAwait(false) && IsUnlocked; }
        finally { Interaction.Release(); }
    }
}
