using System;

namespace PCL.Core.Utils.Secret;

public sealed class CredentialVaultLockedException : InvalidOperationException
{
    public CredentialVaultLockedException() : base("Credential vault is locked.") { }
}
