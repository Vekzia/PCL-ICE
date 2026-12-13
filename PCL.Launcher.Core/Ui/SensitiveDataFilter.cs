namespace PCL;

public static class SensitiveDataFilter
{
    public static string FilterUserName(string raw, char filterChar)
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(userProfile) || !raw.Contains(userProfile))
            return raw;

        var userName = Path.GetFileName(userProfile);
        if (string.IsNullOrEmpty(userName))
            return raw;

        return raw.Replace(
            userProfile,
            userProfile.Replace(userName, new string(filterChar, userName.Length)));
    }

    public static string FilterAccessToken(
        string raw,
        char filterChar,
        string? knownToken = null,
        string? knownUuid = null)
    {
        return PCL.Core.Logging.CredentialRedactor.Redact(raw, [knownToken]);
    }
}
