using System.Text.Json;
using PCL.Core.App.Configuration;
using PCL.Core.App.Storage;
using PCL.Core.Utils;

namespace PCL.Launcher.Authoring;

/// <summary>Captures current preferences, excluding all credential and runtime-state declarations.</summary>
public static class PresetCapture
{
    public static DistributionPreset Capture(string name, string dataRoot, string? instance = null)
    {
        if (!ConfigService.IsInitialized) throw new InvalidOperationException("Configuration must be initialized before capturing preferences.");
        var rules = new List<FixedConfigurationValue>();
        var instancePath = instance is null ? null : Path.GetFullPath(instance, dataRoot);
        foreach (var item in PresetPreferenceCatalog.Items.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var value = item.Source == ConfigSource.GameInstance && instancePath is null
                ? item.DefaultValueNoType : item.GetValueNoType(item.Source == ConfigSource.GameInstance ? instancePath : null);
            if (value is string path) value = PortableConfigPaths.Transform(item.Key, path, true, dataRoot);
            rules.Add(new(item.Key, item.Source, JsonSerializer.SerializeToElement(value, item.Type, JsonCompat.SerializerOptions),
                item.Source == ConfigSource.GameInstance && instancePath is not null ? Path.GetRelativePath(dataRoot, instancePath).Replace(Path.DirectorySeparatorChar, '/') : null));
        }
        return new DistributionPreset { Name = name, Settings = rules }.Validate(dataRoot);
    }
}
