namespace PCL.Core.Minecraft.Profile;

/// <summary>Account creation policy shared by login and instance setup.</summary>
public static class AccountPolicy
{
    public static bool CanCreateOffline => true;
    public static bool CanCreateThirdParty => true;
}
