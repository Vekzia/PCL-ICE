using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PCL.Core.Logging;
using PCL.Core.Utils.Secret;
using PCL.Core.Utils;

namespace PCL.Core.App.Configuration.Storage;

public class EncryptedFileConfigStorage(ConfigStorage source) : ConfigStorage
{
    public ConfigStorage Source { get; } = source;

    private static readonly JsonSerializerOptions _SerializerOptions = new(JsonCompat.SerializerOptions)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        AllowOutOfOrderMetadataProperties = true,
    };

    protected override bool OnAccess<TKey, TValue>(StorageAction action, ref TKey key, [NotNullWhen(true)] ref TValue value, object? argument)
    {
        if (CredentialVaultService.IsEnabled)
        {
            var vaultKey = key?.ToString() ?? throw new ArgumentException("Missing credential key.");
            if (!CredentialVaultService.IsUnlocked)
            {
                if (action is StorageAction.Set or StorageAction.Delete) CredentialVaultService.ThrowIfLocked();
                return false;
            }
            var vault = CredentialVaultService.Vault;
            switch (action)
            {
                case StorageAction.Set:
                    vault.Write(vaultKey, typeof(TValue) == typeof(string) ? value?.ToString() ?? string.Empty : JsonSerializer.Serialize(value, _SerializerOptions));
                    return false;
                case StorageAction.Delete:
                    vault.Delete(vaultKey);
                    return false;
                case StorageAction.Exists:
                    Unsafe.As<TValue, bool>(ref value) = vault.Contains(vaultKey);
                    return value is not null;
                case StorageAction.Get:
                    if (!vault.TryRead(vaultKey, out var plaintext)) return false;
                    if (typeof(TValue) == typeof(string)) Unsafe.As<TValue, string>(ref value) = plaintext;
                    else if (typeof(TValue) == typeof(bool)) Unsafe.As<TValue, bool>(ref value) = plaintext.ToLowerInvariant() is "true" or "1";
                    else value = JsonSerializer.Deserialize<TValue>(plaintext, _SerializerOptions) ?? throw new InvalidOperationException("Invalid credential value.");
                    return value is not null;
            }
        }
        try
        {
            switch (action)
            {
                case StorageAction.Set:
                {
                    // 序列化
                    var type = typeof(TValue);
                    string strValue;
                    if (type == typeof(string)) strValue = value?.ToString() ?? string.Empty;
                    else strValue = JsonSerializer.Serialize(value, _SerializerOptions);
                    // 加密
                    strValue = EncryptHelper.SecretEncrypt(strValue);
                    return Source.Access(StorageAction.Set, ref key, ref strValue, argument);
                }
                case StorageAction.Get:
                {
                    // 获取加密值
                    string? raw = null;
                    var hasOutput = Source.Access(StorageAction.Get, ref key, ref raw, argument);
                    if (!hasOutput) return false;
                    // 解密
                    var decrypted = EncryptHelper.SecretDecrypt(raw);
                    // 反序列化
                    var type = typeof(TValue);
                    if (type == typeof(bool)) Unsafe.As<TValue, bool>(ref value) = decrypted.ToLowerInvariant() is "true" or "1";
                    else if (type == typeof(string)) Unsafe.As<TValue, string>(ref value) = decrypted;
                    else value = JsonSerializer.Deserialize<TValue>(decrypted, _SerializerOptions) ?? throw new NullReferenceException("Decryption produced a null reference");
                    return hasOutput;
                }
                default: return Source.Access(action, ref key, ref value, argument);
            }
        }
        catch (Exception ex)
        {
            LogWrapper.Error(ex, "Config", "无法处理加解密");
            return false;
        }
    }
}
