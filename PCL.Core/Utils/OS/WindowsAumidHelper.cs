using PCL.Core.App.Branding;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace PCL.Core.Utils.OS;

[SupportedOSPlatform("windows")]
public static class WindowsAumidHelper
{
    public static string Aumid => IceBrandProfile.Current.AppUserModelId;

    public static bool HasAumid()
    {
        using var key =
            Registry.CurrentUser.OpenSubKey(
                string.Concat(@"Software\Classes\AppUserModelId\", Aumid));
        return key is not null;
    }

    public static void RegisterAumid()
    {
        // .NET 8 在正常情况下不可能返回 null，如果炸了不应该包住而是让他炸下去
        using var key = Registry.CurrentUser.CreateSubKey(
            string.Concat(@"Software\Classes\AppUserModelId\", Aumid));
        key.SetValue("DisplayName", IceBrandProfile.Current.Name);
        key.SetValue("IconUri", WindowsIconHelper.GetIconPath());
        key.SetValue("IconBackgroundColor", "1277D2");
    }

    public static void UnregisterAumid()
    {
        Registry.CurrentUser.DeleteSubKey(
            string.Concat(@"Software\Classes\AppUserModelId\", Aumid),
            false);
    }
}