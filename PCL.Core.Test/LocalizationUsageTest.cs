using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PCL.Core.Test;

[TestClass]
public partial class LocalizationUsageTest
{
    [TestMethod]
    public void StaticLocalizationKeysShouldExistInCompleteLanguages()
    {
        var root = GetRepositoryRoot();
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (var directory in Directory.EnumerateDirectories(root, "PCL.*")
                     .Where(path => !Path.GetFileName(path).EndsWith("Test", StringComparison.Ordinal)
                         && !Path.GetFileName(path).EndsWith("SourceGenerators", StringComparison.Ordinal)
                         && Path.GetFileName(path) != "PCL.Localization"))
        {
            if (!Directory.Exists(directory)) continue;
            foreach (var file in Directory.EnumerateFiles(
                         directory,
                         "*.*",
                         SearchOption.AllDirectories))
            {
                var extension = Path.GetExtension(file);
                if (extension is not (".cs" or ".axaml")) continue;
                if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                    || file.Contains(
                        $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                    continue;

                var text = File.ReadAllText(file);
                foreach (Match match in LangTextRegex().Matches(text))
                    if (!match.Groups[1].Value.EndsWith('.')) used.Add(match.Groups[1].Value);
                foreach (Match match in LocRegex().Matches(text))
                    used.Add(match.Groups[1].Value);
                foreach (Match match in IndirectUiKeyRegex().Matches(text))
                    used.Add(match.Groups[1].Value);
            }
        }

        foreach (var language in new[] { "zh-CN", "zh-TW", "en-US", "en-GB" })
        {
            var keys = LoadKeys(Path.Combine(root, "PCL.Localization", "Languages", $"{language}.axaml"));
            var missing = used.Except(keys).OrderBy(key => key, StringComparer.Ordinal).ToArray();
            Assert.IsEmpty(
                missing,
                $"Code references keys missing from {language}: {string.Join(", ", missing)}");
        }
    }

    [TestMethod]
    public void DynamicCredentialVaultStatesShouldHaveTranslations()
    {
        var root = GetRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(root, "PCL.Core", "Utils", "Secret", "CredentialVaultService.cs"));
        var declaration = Regex.Match(source, @"enum\s+CredentialVaultState\s*\{([^}]+)\}");
        Assert.IsTrue(declaration.Success, "CredentialVaultState declaration was not found.");
        var states = declaration.Groups[1].Value.Split(',').Select(value => value.Trim().Split('=')[0].Trim()).Where(value => value.Length > 0);
        foreach (var language in new[] { "zh-CN", "zh-TW", "en-US", "en-GB" })
        {
            var keys = LoadKeys(Path.Combine(root, "PCL.Localization", "Languages", $"{language}.axaml"));
            foreach (var state in states)
                Assert.Contains($"Setup.Storage.State.{state}", keys, $"{language} is missing a credential vault state.");
        }
    }

    [TestMethod]
    public void DynamicAuthoringPhasesShouldHaveTranslations()
    {
        var root = GetRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(root, "PCL.Launcher.Authoring", "AuthoringService.cs"));
        var phases = Regex.Matches(source, "Report\\(new\\(\"([A-Za-z]+)\"")
            .Select(match => match.Groups[1].Value).Distinct().ToArray();
        Assert.IsNotEmpty(phases, "No authoring progress phases were found.");
        foreach (var language in new[] { "zh-CN", "zh-TW", "en-US", "en-GB" })
        {
            var keys = LoadKeys(Path.Combine(root, "PCL.Localization", "Languages", $"{language}.axaml"));
            foreach (var phase in phases)
                Assert.Contains($"Authoring.Phase.{phase}", keys, $"{language} is missing an authoring phase.");
        }
    }

    private static HashSet<string> LoadKeys(string path)
    {
        var document = XDocument.Load(path);
        return document
            .Descendants()
            .Where(element => element.Name.LocalName == "String")
            .Select(element =>
                element.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))
                    ?.Value)
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Select(key => key!)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string GetRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "PCL.Core")))
                return directory.FullName;
            directory = directory.Parent;
        }

        Assert.Fail("无法定位仓库根目录");
        return string.Empty;
    }

    [GeneratedRegex("Lang\\.Text\\(\\s*\"([^\"]+)\"", RegexOptions.Compiled)]
    private static partial Regex LangTextRegex();

    [GeneratedRegex(@"\{loc:Loc\s+([A-Za-z0-9_.]+)\s*\}", RegexOptions.Compiled)]
    private static partial Regex LocRegex();
    // Includes helper arguments, stored key names, and keys selected by conditional expressions.
    [GeneratedRegex("\"((?:Setup\\.Storage|Launch\\.Account\\.Token|Authoring|Main\\.Title)\\.[A-Za-z0-9_]+(?:\\.[A-Za-z0-9_]+)*)\"", RegexOptions.Compiled)]
    private static partial Regex IndirectUiKeyRegex();
}