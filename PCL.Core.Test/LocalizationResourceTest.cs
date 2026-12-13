using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PCL.Core.Test;

/// <summary>Resource-only checks that run without loading the launcher or a UI backend.</summary>
[TestClass]
public sealed class LocalizationResourceTest
{
    private static readonly string[] CompleteLanguages = ["zh-CN", "zh-TW", "en-US", "en-GB"];

    [TestMethod]
    public void CompleteLanguagesShouldHaveIdenticalNonEmptyKeys()
    {
        var baseKeys = LoadValues("zh-CN").Keys.ToHashSet(StringComparer.Ordinal);
        Assert.IsTrue(baseKeys.Count > 3000, "The complete dictionaries should contain the launcher's full vocabulary.");
        foreach (var language in CompleteLanguages)
        {
            var values = LoadValues(language);
            Assert.IsTrue(baseKeys.SetEquals(values.Keys), $"{language} has a different key set.");
            var empty = values.Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => entry.Key).ToArray();
            Assert.IsEmpty(empty, $"{language} has empty values: {string.Join(", ", empty)}");
        }
    }

    [TestMethod]
    public void AllResourceDictionariesShouldHaveUniqueValidKeysAndMetadata()
    {
        foreach (var path in Directory.EnumerateFiles(GetLanguageDirectory(), "*.axaml"))
        {
            var entries = ReadEntries(path).ToArray();
            var keys = entries.Select(entry => entry.Key).ToArray();
            Assert.IsNotEmpty(keys, $"{path} is empty.");
            var duplicates = keys.GroupBy(key => key, StringComparer.Ordinal)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
            Assert.IsEmpty(duplicates, $"{path} has duplicate keys: {string.Join(", ", duplicates)}");
            foreach (var key in keys)
                Assert.IsTrue(!string.IsNullOrWhiteSpace(key) && key.Contains('.') && !key.Any(char.IsWhiteSpace),
                    $"{path} has an invalid key: {key}");
            var values = entries.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
            var code = Path.GetFileNameWithoutExtension(path);
            Assert.AreEqual(code, values["Meta.Code"]);
            Assert.IsFalse(string.IsNullOrWhiteSpace(values["Meta.Name"]));
            _ = CultureInfo.GetCultureInfo(code);
        }
    }

    [TestMethod]
    public void CompleteLanguageFormatPlaceholdersShouldMatchBaseLanguage()
    {
        var baseValues = LoadValues("zh-CN");
        foreach (var language in CompleteLanguages.Where(language => language != "zh-CN"))
        foreach (var (key, value) in LoadValues(language))
        {
            var expected = GetPlaceholders(baseValues[key]);
            CollectionAssert.AreEqual(expected, GetPlaceholders(value), $"{language}/{key} changes the format arguments.");
            if (expected.Length == 0) continue;
            _ = CompositeFormat.Parse(value);
            _ = CompositeFormat.Parse(baseValues[key]);
        }
    }

    [TestMethod]
    public void EnglishHanCharactersShouldOnlyAppearInOriginalNamesAndNotices()
    {
        // Restrict each exception to the original name, not to the entire resource value.
        var allowedText = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Setup.About.OriginalAuthor.Name"] = ["龙腾猫跃"],
            ["Setup.About.UpstreamLegal.CopyrightText"] = ["龙腾猫跃"],
            ["Setup.About.Legal.CopyrightText"] = ["龙腾猫跃"],
            ["Setup.About.SpecialThanks.Name.Mcmod"] = ["MC 百科"],
            ["Setup.About.SpecialThanks.Name.Yunmoan"] = ["云默安", "至远光辉"],
            ["Update.CommunityNotice.Body"] = ["龙腾猫跃"]
        };
        foreach (var language in new[] { "en-US", "en-GB" })
        foreach (var (key, value) in LoadValues(language))
        {
            var text = value;
            if (allowedText.TryGetValue(key, out var names))
                foreach (var name in names)
                    text = text.Replace(name, string.Empty, StringComparison.Ordinal);
            Assert.IsFalse(Regex.IsMatch(text, @"[\p{IsCJKUnifiedIdeographs}\p{IsCJKUnifiedIdeographsExtensionA}\p{IsCJKCompatibilityIdeographs}]"),
                $"{language}/{key} contains untranslated Chinese text.");
        }
    }

    private static string[] GetPlaceholders(string text) => Regex
        .Matches(text, @"(?<!\{)\{(\d+)(?:,-?\d+)?(?::[^{}]+)?\}(?!\})")
        .Select(match => match.Groups[1].Value)
        .OrderBy(value => value, StringComparer.Ordinal)
        .ToArray();

    private static Dictionary<string, string> LoadValues(string language) => ReadEntries(
            Path.Combine(GetLanguageDirectory(), $"{language}.axaml"))
        .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);

    private static IEnumerable<KeyValuePair<string, string>> ReadEntries(string path) => XDocument
        .Load(path)
        .Descendants()
        .Where(element => element.Name.LocalName == "String")
        .Select(element => new KeyValuePair<string, string>(
            element.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value ?? string.Empty,
            element.Value));

    private static string GetLanguageDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "PCL.Localization", "Languages");
            if (Directory.Exists(path)) return path;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the repository's localization resources.");
    }
}
