using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Linq;
using System.Threading;
using PCL.Core.App.Configuration.Storage;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.App.Storage;
using PCL.Core.Utils.Encryption;
using PCL.Core.Utils.Secret;

namespace PCL.Core.Test.Utils.Secret;

[TestClass]
public sealed class PortableVaultTest
{
    private string _root = null!;
    [TestInitialize] public void Setup() { _root = Path.Combine(Path.GetTempPath(), "ice-vault-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_root); }
    [TestCleanup] public void Cleanup() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    [TestMethod]
    public void VaultMovesBetweenRootsAndPasswordCanChange()
    {
        var first = Path.Combine(_root, "a", "credentials.v1.vault");
        using (var vault = new PasswordCredentialVault(first))
        {
            vault.Create("synthetic-password-one");
            vault.Write("Profile", "synthetic-refresh-token");
            Assert.IsTrue(vault.Contains("Profile"));
            Assert.IsFalse(File.ReadAllText(first).Contains("synthetic-refresh-token", StringComparison.Ordinal));
            vault.ChangePassword("synthetic-password-one", "synthetic-password-two");
        }
        var second = Path.Combine(_root, "b", "credentials.v1.vault");
        Directory.CreateDirectory(Path.GetDirectoryName(second)!); File.Copy(first, second);
        using var moved = new PasswordCredentialVault(second);
        var before = File.ReadAllBytes(second);
        Assert.IsFalse(moved.Unlock("synthetic-password-one"));
        Assert.IsFalse(moved.IsUnlocked);
        Assert.AreSequenceEqual(before, File.ReadAllBytes(second));
        Assert.IsTrue(moved.Unlock("synthetic-password-two"));
        Assert.IsTrue(moved.TryRead("Profile", out var value)); Assert.AreEqual("synthetic-refresh-token", value);
        Assert.IsTrue(moved.Delete("Profile")); Assert.IsFalse(moved.Contains("Profile"));
        moved.Lock(); Assert.IsFalse(moved.TryRead("Profile", out _));
    }

    [TestMethod]
    public void DamagedVaultNeverGetsReplacedOnUnlockOrCreate()
    {
        var path = Path.Combine(_root, "credentials.v1.vault");
        using var vault = new PasswordCredentialVault(path);
        vault.Create("synthetic-password"); vault.Write("key", "fixture"); vault.Lock();
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
        json["Iterations"] = int.MaxValue;
        File.WriteAllText(path, json.ToJsonString()); var damaged = File.ReadAllBytes(path);
        Assert.IsFalse(vault.Unlock("synthetic-password"));
        Assert.Throws<IOException>(() => vault.Create("replacement-password"));
        Assert.AreSequenceEqual(damaged, File.ReadAllBytes(path));
    }

    [TestMethod]
    public void RootReferencesMoveAndTraversalIsRejected()
    {
        var oldRoot = Path.Combine(_root, "old"); var newRoot = Path.Combine(_root, "new");
        var layout = new StorageLayout(oldRoot);
        foreach (var path in new[] { layout.Data, layout.Shared, layout.Local, layout.State, layout.Temp, layout.Java, layout.Minecraft }) Assert.IsTrue(PortablePathReference.IsWithin(path, oldRoot));
        var encoded = PortablePathReference.Encode(Path.Combine(oldRoot, "Java", "bin", "java.exe"), oldRoot);
        Assert.AreEqual(Path.Combine(newRoot, "Java", "bin", "java.exe"), PortablePathReference.Resolve(encoded, newRoot));
        Assert.Throws<ArgumentException>(() => PortablePathReference.Resolve("root:../escape", newRoot));
        Assert.Throws<ArgumentException>(() => PortablePathReference.Resolve("root:" + Path.Combine(_root, "escape"), newRoot));
        Assert.Throws<ArgumentException>(() => new StorageLayout(newRoot, shared: Path.Combine(_root, "outside")));
        Assert.Throws<ArgumentException>(() => PortablePathReference.Resolve("root:..\\escape", newRoot));
        Assert.Throws<ArgumentException>(() => PortablePathReference.Resolve("external:relative", newRoot));
        var external = Path.Combine(_root, "outside", "java");
        Assert.AreEqual(external, PortablePathReference.Resolve(PortablePathReference.Encode(external, oldRoot), newRoot));
    }

    [TestMethod]
    public void SyntheticMigrationPreservesSourceAndPublishesVerifiedCredentials()
    {
        var source = Path.Combine(_root, "legacy"); Directory.CreateDirectory(source);
        var key = RandomNumberGenerator.GetBytes(32);
        var keyFile = Path.Combine(source, "UserKey.bin");
        File.WriteAllBytes(keyFile, EncryptHelper.EncryptionData.ToBytes(new EncryptHelper.EncryptionData { Version = 999, Data = key }));
        var encrypted = Convert.ToBase64String(EncryptHelper.EncryptionData.ToBytes(new EncryptHelper.EncryptionData { Version = 2, Data = AesGcmProvider.Instance.Encrypt(Encoding.UTF8.GetBytes("{\"profiles\":[]}"), key) }));
        var configFile = Path.Combine(source, "config.v1.json");
        File.WriteAllText(configFile, JsonSerializer.Serialize(new Dictionary<string, object> { ["Profile"] = encrypted, ["SystemHttpProxyCustomPassword"] = "synthetic-proxy-password", ["ordinary"] = 42 }));
        var configBefore = File.ReadAllBytes(configFile); var keyBefore = File.ReadAllBytes(keyFile);
        var target = Path.Combine(_root, "copied");
        LegacyPortableMigration.Migrate(source, target, "migration-password", readerFactory: p => new LegacyCredentialReader(p, new SyntheticProtector()));
        Assert.AreSequenceEqual(configBefore, File.ReadAllBytes(configFile)); Assert.AreSequenceEqual(keyBefore, File.ReadAllBytes(keyFile));
        using var vault = new PasswordCredentialVault(new StorageLayout(target).VaultPath);
        Assert.IsTrue(vault.Unlock("migration-password")); Assert.IsTrue(vault.TryRead("Profile", out var profile)); Assert.AreEqual("{\"profiles\":[]}", profile);
        Assert.IsTrue(vault.TryRead("SystemHttpProxyCustomPassword", out var proxy)); Assert.AreEqual("synthetic-proxy-password", proxy);
        Assert.IsFalse(File.Exists(Path.Combine(target, "Shared", "UserKey.bin")));
        Assert.IsFalse(File.ReadAllText(Path.Combine(target, "Shared", "config.v1.json")).Contains("synthetic-proxy-password", StringComparison.Ordinal));
    }
    [TestMethod]
    public void LockedOperationsAndWrongPasswordLeaveEveryFileUntouched()
    {
        var path = Path.Combine(_root, "credentials.v1.vault");
        using var vault = new PasswordCredentialVault(path);
        vault.Create("synthetic-password"); vault.Write("key", "fixture");
        var snapshot = Snapshot(_root);
        vault.Lock();
        Assert.IsFalse(vault.Unlock("wrong-password"));
        Assert.Throws<InvalidOperationException>(() => vault.Write("key", "changed"));
        Assert.Throws<InvalidOperationException>(() => vault.Delete("key"));
        Assert.Throws<InvalidOperationException>(() => vault.WriteBatch(new Dictionary<string, string> { ["key"] = "changed" }));
        Assert.Throws<InvalidOperationException>(() => vault.ChangePassword("synthetic-password", "new-password"));
        AssertSnapshot(snapshot, _root);
    }

    [TestMethod]
    public void AuthenticatedDamageAndStaleWriterNeverOverwriteVault()
    {
        var path = Path.Combine(_root, "credentials.v1.vault");
        using var first = new PasswordCredentialVault(path);
        first.Create("synthetic-password"); first.Write("key", "first");
        using var stale = new PasswordCredentialVault(path);
        Assert.IsTrue(stale.Unlock("synthetic-password"));
        first.Write("key", "latest");
        var current = File.ReadAllBytes(path);
        Assert.Throws<IOException>(() => stale.Write("key", "stale"));
        Assert.AreSequenceEqual(current, File.ReadAllBytes(path));
        var envelope = JsonSerializer.Deserialize<PasswordCredentialVault.Envelope>(current)!;
        envelope.Payload[0] ^= 1;
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(envelope));
        var damaged = Snapshot(_root);
        first.Lock(); Assert.IsFalse(first.Unlock("synthetic-password"));
        Assert.Throws<IOException>(() => first.Create("replacement-password"));
        AssertSnapshot(damaged, _root);
    }

    [TestMethod]
    public void FullMigrationCopiesAllRootsAndRebasesLocalReferences()
    {
        var source = Path.Combine(_root, "legacy"); Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "config.v1.json"), "{\"ordinary\":42}");
        var data = Path.Combine(_root, "data"); var local = Path.Combine(_root, "cache");
        var minecraft = Path.Combine(_root, "minecraft"); var java = Path.Combine(_root, "java");
        foreach (var directory in new[] { data, local, minecraft, java }) { Directory.CreateDirectory(directory); File.WriteAllText(Path.Combine(directory, "fixture.txt"), directory); }
        var localConfig = new YamlFileProvider(Path.Combine(data, "config.v1.yml"));
        localConfig.Set("LaunchFolderSelect", minecraft);
        localConfig.Set("LaunchFolders", "Game>" + minecraft);
        localConfig.Set("LaunchArgumentJavaUser", JsonSerializer.Serialize(new[] { new { Path = Path.Combine(java, "bin", "java.exe") } }));
        localConfig.Sync();
        var instanceDirectory = Path.Combine(minecraft, "versions", "fixture", "PCL"); Directory.CreateDirectory(instanceDirectory);
        var instanceConfig = new YamlFileProvider(Path.Combine(instanceDirectory, "config.v1.yml"));
        instanceConfig.Set("VersionArgumentJavaSelect", JsonSerializer.Serialize(new { kind = "exist", JavaExePath = Path.Combine(java, "bin", "java.exe") })); instanceConfig.Sync();
        var original = Snapshot(_root);
        var target = Path.Combine(_root, "pc-one");
        LegacyPortableMigration.Migrate(source, target, "migration-password", data, local, sourceMinecraftDirectory: minecraft, sourceJavaDirectory: java);
        foreach (var pair in original) Assert.AreSequenceEqual(pair.Value, File.ReadAllBytes(Path.Combine(_root, pair.Key)));
        var moved = Path.Combine(_root, "pc-two"); Directory.Move(target, moved);
        var layout = new StorageLayout(moved);
        foreach (var directory in new[] { layout.Data, layout.Local, layout.Minecraft, layout.Java }) Assert.IsTrue(File.Exists(Path.Combine(directory, "fixture.txt")));
        var copiedConfig = new YamlFileProvider(Path.Combine(layout.Data, "config.v1.yml"));
        Assert.AreEqual(layout.Minecraft, PortablePathReference.Resolve(copiedConfig.Get<string>("LaunchFolderSelect"), moved));
        Assert.AreEqual("Game>root:.minecraft", copiedConfig.Get<string>("LaunchFolders"));
        var javaList = System.Text.Json.Nodes.JsonNode.Parse(copiedConfig.Get<string>("LaunchArgumentJavaUser"))!;
        Assert.AreEqual(Path.Combine(layout.Java, "bin", "java.exe"), PortablePathReference.Resolve(javaList[0]!["Path"]!.GetValue<string>(), moved));
        var movedInstanceConfig = new YamlFileProvider(Path.Combine(layout.Minecraft, "versions", "fixture", "PCL", "config.v1.yml"));
        var movedPreference = System.Text.Json.Nodes.JsonNode.Parse(movedInstanceConfig.Get<string>("VersionArgumentJavaSelect"))!;
        Assert.AreEqual(Path.Combine(layout.Java, "bin", "java.exe"), PortablePathReference.Resolve(movedPreference["JavaExePath"]!.GetValue<string>(), moved));
        using var vault = new PasswordCredentialVault(layout.VaultPath); Assert.IsTrue(vault.Unlock("migration-password"));
    }

    [TestMethod]
    public void FailedMigrationRemovesStagingAndPreservesSources()
    {
        var source = Path.Combine(_root, "legacy"); Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "config.v1.json"), "{}");
        var data = Path.Combine(_root, "data"); Directory.CreateDirectory(data);
        var config = new YamlFileProvider(Path.Combine(data, "config.v1.yml")); config.Set("LaunchArgumentJavaUser", "invalid-json"); config.Sync();
        var original = Snapshot(_root); var target = Path.Combine(_root, "failed");
        Assert.Throws<JsonException>(() => LegacyPortableMigration.Migrate(source, target, "migration-password", data));
        Assert.IsFalse(Directory.Exists(target)); AssertSnapshot(original, _root);
        Assert.AreEqual(0, Directory.GetDirectories(_root, "*.migration-*").Length);
    }

    [TestMethod]
    public void ScalarListAndJavaPreferenceCodecsSurviveRootCopy()
    {
        var first = Path.Combine(_root, "first"); var second = Path.Combine(_root, "second");
        var game = Path.Combine(first, ".minecraft"); var java = Path.Combine(first, "Java", "bin", "java.exe");
        var encoded = PortableConfigPaths.Transform("LaunchFolderSelect", game, true, first);
        Assert.AreEqual("root:.minecraft", encoded);
        Assert.AreEqual(Path.Combine(second, ".minecraft"), PortableConfigPaths.Transform("LaunchFolderSelect", encoded, false, second));
        var preference = JsonSerializer.Serialize(new { kind = "exist", JavaExePath = java });
        var encodedPreference = PortableConfigPaths.Transform("VersionArgumentJavaSelect", preference, true, first);
        var resolvedPreference = System.Text.Json.Nodes.JsonNode.Parse(PortableConfigPaths.Transform("VersionArgumentJavaSelect", encodedPreference, false, second))!;
        Assert.AreEqual(Path.Combine(second, "Java", "bin", "java.exe"), resolvedPreference["JavaExePath"]!.GetValue<string>());
        var folders = PortableConfigPaths.Transform("LaunchFolders", "Game>" + game, true, first);
        Assert.AreEqual("Game>" + Path.Combine(second, ".minecraft"), PortableConfigPaths.Transform("LaunchFolders", folders, false, second));
        var javaList = PortableConfigPaths.Transform("LaunchArgumentJavaUser", JsonSerializer.Serialize(new[] { new { Path = java } }), true, first);
        var resolvedList = System.Text.Json.Nodes.JsonNode.Parse(PortableConfigPaths.Transform("LaunchArgumentJavaUser", javaList, false, second))!;
        Assert.AreEqual(Path.Combine(second, "Java", "bin", "java.exe"), resolvedList[0]!["Path"]!.GetValue<string>());
        Assert.AreEqual("自动选择", PortableConfigPaths.Transform("LaunchArgumentJavaSelect", "自动选择", true, first));
        Assert.AreEqual("untouched", PortableConfigPaths.Transform("OtherKey", "untouched", true, first));
    }

    [TestMethod]
    public void OfflineLegacyProfilesMigrateWithoutCreatingMachineKey()
    {
        var source = Path.Combine(_root, "legacy"); Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "config.v1.json"), "{}");
        File.WriteAllText(Path.Combine(source, "profiles.json"), "{\"profiles\":[{\"username\":\"Fixture\",\"uuid\":\"synthetic-id\",\"type\":\"offline\"}],\"lastUsed\":0}");
        var original = Snapshot(source); var target = Path.Combine(_root, "target");
        LegacyPortableMigration.Migrate(source, target, "migration-password");
        AssertSnapshot(original, source); Assert.IsFalse(File.Exists(Path.Combine(source, "UserKey.bin")));
        using var vault = new PasswordCredentialVault(new StorageLayout(target).VaultPath);
        Assert.IsTrue(vault.Unlock("migration-password")); Assert.IsTrue(vault.TryRead("Profile", out var profiles));
        StringAssert.Contains(profiles, "Fixture");
    }

    private static Dictionary<string, byte[]> Snapshot(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToDictionary(path => Path.GetRelativePath(root, path), File.ReadAllBytes);
    private static void AssertSnapshot(Dictionary<string, byte[]> expected, string root)
    {
        var actual = Snapshot(root); Assert.AreEqual(expected.Count, actual.Count);
        foreach (var pair in expected) { Assert.IsTrue(actual.ContainsKey(pair.Key)); Assert.AreSequenceEqual(pair.Value, actual[pair.Key]); }
    }

    private sealed class SyntheticProtector : IKeyProtector
    {
        public uint Version => 999;
        public string Description => "Synthetic test fixture";
        public byte[] Unprotect(uint version, byte[] data) => version == 999 ? (byte[])data.Clone() : throw new InvalidDataException();
        public bool TryProtect(byte[] rawKey, out byte[] storeData) { storeData = []; throw new InvalidOperationException("Read-only fixture."); }
    }
}
