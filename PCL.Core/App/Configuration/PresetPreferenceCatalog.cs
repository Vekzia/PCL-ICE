using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using PCL.Core.Utils;

namespace PCL.Core.App.Configuration;

/// <summary>Only declared preferences can be locked; account, cache and runtime state remain writable.</summary>
public static class PresetPreferenceCatalog
{
    private static readonly Lazy<IReadOnlyDictionary<string, ConfigItem>> Preferences = new(() =>
    {
        var declaredKeys = Collect(typeof(Config)).ToHashSet(StringComparer.Ordinal);
        return ConfigService.GetDeclaredItems().Where(item => declaredKeys.Contains(item.Key) && item.Source != ConfigSource.SharedEncrypt)
            .ToDictionary(item => item.Key, StringComparer.Ordinal);
    });

    public static IReadOnlyCollection<ConfigItem> Items => Preferences.Value.Values.ToArray();
    public static bool IsPreference(string key) => Preferences.Value.ContainsKey(key);

    public static void Validate(FixedConfigurationValue rule)
    {
        if (!Preferences.Value.TryGetValue(rule.Key, out var item) || item.Source != rule.Source)
            throw new InvalidDataException("Preset setting key or source is invalid: " + rule.Key);
        try
        {
            var value = rule.Value.Deserialize(item.Type, JsonCompat.SerializerOptions);
            if (value is null && item.Type.IsValueType && Nullable.GetUnderlyingType(item.Type) is null)
                throw new JsonException("Null value for a value type.");
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new InvalidDataException("Preset setting value is invalid: " + rule.Key, ex);
        }
    }

    private static IEnumerable<string> Collect(Type type)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        foreach (var attribute in property.CustomAttributes)
            if (attribute.AttributeType.Name is "ConfigItemAttribute`1" or "AnyConfigItemAttribute`1" && attribute.ConstructorArguments.FirstOrDefault().Value is string key)
                yield return key;
        foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            foreach (var key in Collect(nested)) yield return key;
    }
}
