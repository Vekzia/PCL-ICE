using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PCL.Core.Utils.Secret;

/// <summary>Password-only, portable authenticated credential store. No OS/user-bound key material.</summary>
public sealed class PasswordCredentialVault : IDisposable
{
    public const int KdfIterations = 600_000;
    private const int MaxFileBytes = 32 * 1024 * 1024;
    private readonly object _gate = new();
    private readonly string _path;
    private Envelope? _envelope;
    private byte[]? _dek;
    private Dictionary<string, string>? _values;
    public string FilePath => _path;
    public bool Exists => File.Exists(_path);
    public bool IsUnlocked { get { lock (_gate) return _dek is not null; } }

    public PasswordCredentialVault(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Vault path must be absolute.", nameof(path));
        _path = Path.GetFullPath(path);
    }

    public void Create(string password)
    {
        ValidatePassword(password);
        lock (_gate)
        {
            if (Exists) throw new IOException("A vault already exists. Unlock it instead.");
            var dek = RandomNumberGenerator.GetBytes(32);
            var envelope = new Envelope { VaultId = Guid.NewGuid().ToString("N"), Revision = 1 };
            try
            {
                Wrap(envelope, dek, password);
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                Persist(envelope, dek, values, false);
                Clear();
                _envelope = envelope;
                _dek = dek;
                _values = values;
            }
            catch { CryptographicOperations.ZeroMemory(dek); throw; }
        }
    }

    /// <summary>Wrong passwords and damaged stores stay locked; the original file is untouched.</summary>
    public bool Unlock(string password)
    {
        lock (_gate)
        {
            Clear();
            byte[]? dek = null;
            try
            {
                var envelope = ReadEnvelope(_path);
                dek = Unwrap(envelope, password);
                var values = ReadPayload(envelope, dek);
                _envelope = envelope;
                _values = values;
                _dek = dek;
                return true;
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException or InvalidDataException or ArgumentException)
            {
                if (dek is not null) CryptographicOperations.ZeroMemory(dek);
                return false;
            }
        }
    }

    public void Lock() { lock (_gate) Clear(); }
    public void Dispose() => Lock();
    public bool TryRead(string key, [NotNullWhen(true)] out string? value)
    {
        lock (_gate)
        {
            value = null;
            return _values is not null && _values.TryGetValue(key, out value);
        }
    }
    public bool Contains(string key) { lock (_gate) return _values?.ContainsKey(key) == true; }
    public void Write(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        if (key.Length > 1024 || value.Length > MaxFileBytes / 2) throw new ArgumentOutOfRangeException(nameof(value));
        lock (_gate)
        {
            RequireUnlocked();
            var values = new Dictionary<string, string>(_values!, StringComparer.Ordinal) { [key] = value };
            Commit(values);
        }
    }
    public bool Delete(string key)
    {
        lock (_gate)
        {
            RequireUnlocked();
            var values = new Dictionary<string, string>(_values!, StringComparer.Ordinal);
            if (!values.Remove(key)) return false;
            Commit(values);
            return true;
        }
    }
    /// <summary>Single atomic transaction for migrations, with read-back verification before publication.</summary>
    public void WriteBatch(IReadOnlyDictionary<string, string> entries)
    {
        lock (_gate)
        {
            RequireUnlocked();
            var values = new Dictionary<string, string>(_values!, StringComparer.Ordinal);
            foreach (var pair in entries)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length > 1024 || pair.Value is null) throw new ArgumentException("Invalid vault entry.");
                values[pair.Key] = pair.Value;
            }
            Commit(values);
        }
    }
    public void ChangePassword(string oldPassword, string newPassword)
    {
        ValidatePassword(newPassword);
        lock (_gate)
        {
            RequireUnlocked();
            var disk = ReadEnvelope(_path);
            var verified = Unwrap(disk, oldPassword);
            try
            {
                if (!CryptographicOperations.FixedTimeEquals(verified, _dek!)) throw new CryptographicException("Vault key mismatch.");
                var next = Clone(_envelope!);
                next.Revision = checked(next.Revision + 1);
                Wrap(next, _dek!, newPassword);
                Persist(next, _dek!, _values!, true);
                _envelope = next;
            }
            finally { CryptographicOperations.ZeroMemory(verified); }
        }
    }
    private void Commit(Dictionary<string, string> values)
    {
        var next = Clone(_envelope!);
        next.Revision = checked(next.Revision + 1);
        Persist(next, _dek!, values, true);
        _envelope = next;
        _values = values;
    }
    private void RequireUnlocked() { if (_dek is null) throw new InvalidOperationException("Credential vault is locked."); }
    private void Clear()
    {
        if (_dek is not null) CryptographicOperations.ZeroMemory(_dek);
        _dek = null;
        _values?.Clear();
        _values = null;
        _envelope = null;
    }
    private static void ValidatePassword(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length < 8 || password.Length > 1024) throw new ArgumentException("Password must contain 8 to 1024 characters.", nameof(password));
    }
    private static byte[] Aad(Envelope e, string purpose) => Encoding.UTF8.GetBytes($"PCL-Ice-Vault|{e.SchemaVersion}|{e.VaultId}|{purpose}");
    private static byte[] PayloadAad(Envelope e) => Aad(e, $"payload|{e.Revision}");
    private static void Wrap(Envelope e, byte[] dek, string password)
    {
        e.Salt = RandomNumberGenerator.GetBytes(32);
        e.Iterations = KdfIterations;
        e.WrapNonce = RandomNumberGenerator.GetBytes(12);
        e.WrapTag = new byte[16];
        e.WrappedDek = new byte[32];
        var kek = Rfc2898DeriveBytes.Pbkdf2(password, e.Salt, e.Iterations, HashAlgorithmName.SHA256, 32);
        try { using var aes = new AesGcm(kek, 16); aes.Encrypt(e.WrapNonce, dek, e.WrappedDek, e.WrapTag, Aad(e, "dek")); }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }
    private static byte[] Unwrap(Envelope e, string password)
    {
        if (password.Length > 1024) throw new CryptographicException("Invalid password length.");
        var kek = Rfc2898DeriveBytes.Pbkdf2(password, e.Salt, e.Iterations, HashAlgorithmName.SHA256, 32);
        var dek = new byte[32];
        try { using var aes = new AesGcm(kek, 16); aes.Decrypt(e.WrapNonce, e.WrappedDek, e.WrapTag, dek, Aad(e, "dek")); return dek; }
        catch { CryptographicOperations.ZeroMemory(dek); throw; }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }
    private static Dictionary<string, string> ReadPayload(Envelope e, byte[] dek)
    {
        var plain = new byte[e.Payload.Length];
        try
        {
            using var aes = new AesGcm(dek, 16);
            aes.Decrypt(e.PayloadNonce, e.Payload, e.PayloadTag, plain, PayloadAad(e));
            var values = JsonSerializer.Deserialize<Dictionary<string, string>>(plain) ?? throw new InvalidDataException("Invalid vault payload.");
            if (values.Count > 100_000) throw new InvalidDataException("Too many entries.");
            foreach (var pair in values) if (string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length > 1024 || pair.Value is null) throw new InvalidDataException("Invalid entry.");
            return values;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    private void Persist(Envelope e, byte[] dek, Dictionary<string, string> values, bool replace)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(values);
        try
        {
            if (plain.Length > MaxFileBytes / 2) throw new InvalidDataException("Vault payload exceeds size limit.");
            e.PayloadNonce = RandomNumberGenerator.GetBytes(12);
            e.PayloadTag = new byte[16];
            e.Payload = new byte[plain.Length];
            using var aes = new AesGcm(dek, 16);
            aes.Encrypt(e.PayloadNonce, plain, e.Payload, e.PayloadTag, PayloadAad(e));
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, e);
                stream.Flush(true);
            }
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            var reread = ReadEnvelope(temporary);
            var checkedValues = ReadPayload(reread, dek);
            if (checkedValues.Count != values.Count) throw new InvalidDataException("Vault verification failed.");
            foreach (var pair in values) if (!checkedValues.TryGetValue(pair.Key, out var value) || value != pair.Value) throw new InvalidDataException("Vault verification failed.");
            if (replace)
            {
                var current = ReadEnvelope(_path);
                if (current.VaultId != _envelope!.VaultId || current.Revision != _envelope.Revision ||
                    !JsonSerializer.SerializeToUtf8Bytes(current).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(_envelope)))
                    throw new IOException("Vault changed on disk; unlock again before writing.");
                ReadPayload(current, dek); // Authenticate the current file before replacing it.
                File.Replace(temporary, _path, _path + ".bak", true);
            }
            else File.Move(temporary, _path, false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static Envelope ReadEnvelope(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 100 or > MaxFileBytes) throw new InvalidDataException("Invalid vault size.");
        var e = JsonSerializer.Deserialize<Envelope>(stream) ?? throw new InvalidDataException("Invalid vault.");
        if (e.SchemaVersion != 1 || e.Kdf != "PBKDF2-SHA256" || e.Iterations is < KdfIterations or > 2_000_000 || e.Revision < 1 || !Guid.TryParseExact(e.VaultId, "N", out _) ||
            e.Salt?.Length != 32 || e.WrapNonce?.Length != 12 || e.WrapTag?.Length != 16 || e.WrappedDek?.Length != 32 ||
            e.PayloadNonce?.Length != 12 || e.PayloadTag?.Length != 16 || e.Payload is null || e.Payload.Length > MaxFileBytes / 2)
            throw new InvalidDataException("Unsupported or damaged vault parameters.");
        return e;
    }
    private static Envelope Clone(Envelope e) => JsonSerializer.Deserialize<Envelope>(JsonSerializer.SerializeToUtf8Bytes(e))!;
    public sealed class Envelope
    {
        public int SchemaVersion { get; set; } = 1;
        public string VaultId { get; set; } = "";
        public long Revision { get; set; }
        public string Kdf { get; set; } = "PBKDF2-SHA256";
        public int Iterations { get; set; } = KdfIterations;
        public byte[] Salt { get; set; } = [];
        public byte[] WrapNonce { get; set; } = [];
        public byte[] WrapTag { get; set; } = [];
        public byte[] WrappedDek { get; set; } = [];
        public byte[] PayloadNonce { get; set; } = [];
        public byte[] PayloadTag { get; set; } = [];
        public byte[] Payload { get; set; } = [];
    }
}
