using PCL.Core.App.Configuration;

namespace PCL.Launcher.Authoring;

/// <summary>Shares the runtime's generated preference metadata without initializing writable providers.</summary>
public static class PresetSettingCatalog
{
    public static bool IsPreference(string key) => PresetPreferenceCatalog.IsPreference(key);
    public static void Validate(FixedConfigurationValue rule) => PresetPreferenceCatalog.Validate(rule);
}
