using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PCL.Core.Utils.Encryption;

namespace PCL.Core.Utils.Secret;

/// <summary>Read-only legacy reader. Never calls EncryptHelper.EncryptionKey or its key-creation/migration path.</summary>
public sealed class LegacyCredentialReader : IDisposable
{
    private readonly byte[] _key;
    public LegacyCredentialReader(string keyFile, IKeyProtector? protector = null)
    {
        var info = new FileInfo(keyFile);
        if (!info.Exists || info.Length is < 12 or > 65536) throw new InvalidDataException("Legacy key file is missing or invalid.");
        var data = EncryptHelper.EncryptionData.FromBytes(File.ReadAllBytes(keyFile));
        protector ??= OperatingSystem.IsWindows()
            ? new WindowsKeyProtector([.. "PCL CE Encryption Key"u8])
            : new ReadOnlyUnixProtector(Path.GetDirectoryName(Path.GetFullPath(keyFile))!);
        _key = protector.Unprotect(data.Version, data.Data);
        if (_key.Length != 32) { CryptographicOperations.ZeroMemory(_key); throw new InvalidDataException("Invalid legacy key size."); }
    }
    public string Decrypt(string encrypted)
    {
        if (string.IsNullOrEmpty(encrypted)) return "";
        var data = Convert.FromBase64String(encrypted);
        byte[] plain;
        if (EncryptHelper.EncryptionData.IsValid(data))
        {
            var content = EncryptHelper.EncryptionData.FromBytes(data);
            IEncryptionProvider provider = content.Version switch
            {
                0 => ChaCha20SoftwareProvider.Instance,
                1 => ChaCha20Poly1305Provider.Instance,
                2 => AesGcmProvider.Instance,
                _ => throw new NotSupportedException("Unsupported legacy cipher.")
            };
            plain = provider.Decrypt(content.Data, _key);
        }
        else
        {
#pragma warning disable CS0618, CS0612
            plain = AesCbcProvider.Instance.Decrypt(data, Encoding.UTF8.GetBytes(IdentifyOld.EncryptKey));
#pragma warning restore CS0618, CS0612
        }
        try { return Encoding.UTF8.GetString(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    private sealed class ReadOnlyUnixProtector(string sourceDirectory) : IKeyProtector
    {
        public uint Version => 3;
        public string Description => "Read-only legacy machine key";
        public bool TryProtect(byte[] rawKey, out byte[] storeData) { storeData = []; throw new NotSupportedException("Read-only legacy reader."); }
        public byte[] Unprotect(uint version, byte[] data)
        {
            if (version != 3) throw new NotSupportedException("Legacy key requires its original operating system.");
            string? machineId = null;
            foreach (var file in new[] { "/etc/machine-id", "/var/lib/dbus/machine-id", Path.Combine(sourceDirectory, "machine-id") })
            {
                if (!File.Exists(file)) continue;
                var value = File.ReadAllText(file).Trim();
                if (value.Length > 0) { machineId = value; break; }
            }
            if (machineId is null) throw new InvalidDataException("Original machine identifier is missing.");
            var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes($"{machineId}\n{Environment.UserName}"), 32, [.. "PCL CE Encryption Key"u8], [.. "PCL CE UserKey v3"u8]);
            try { return AesGcmProvider.Instance.Decrypt(data, key); }
            finally { CryptographicOperations.ZeroMemory(key); }
        }
    }
    public void Dispose() => CryptographicOperations.ZeroMemory(_key);
}
