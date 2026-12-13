using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PCL.Core.Logging;

/// <summary>One full-value credential filter used by logs, dialogs and exported diagnostics.</summary>
public static partial class CredentialRedactor
{
    public const string Replacement = "[redacted]";

    public static string Redact(string text, IEnumerable<string?>? knownSecrets = null)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (knownSecrets is not null)
            foreach (var secret in knownSecrets)
            {
                if (string.IsNullOrEmpty(secret)) continue;
                text = text.Replace(secret, Replacement, StringComparison.Ordinal);
                text = text.Replace(Uri.EscapeDataString(secret), Replacement, StringComparison.OrdinalIgnoreCase);
            }
        text = Xbl().Replace(text, "XBL3.0 x=" + Replacement);
        text = Bearer().Replace(text, "$1" + Replacement);
        text = EscapedJsonValue().Replace(text, "$1\\\"" + Replacement + "\\\"");
        text = JsonValue().Replace(text, "$1\"" + Replacement + "\"");
        text = Query().Replace(text, "$1" + Replacement);
        text = KeyValue().Replace(text, "$1" + Replacement);
        text = CommandLine().Replace(text, "$1" + Replacement);
        return text;
    }

    private const string Keys = @"(?:access[_-]?token|refresh[_-]?token|id[_-]?token|client[_-]?token|client[_-]?secret|password|passwd|authorization|identity[_-]?token|rps[_-]?ticket|xbl(?:[_-]?token)?|xsts(?:[_-]?token)?|user[_-]?tokens|device[_-]?code|code[_-]?verifier|code|token)";

    [GeneratedRegex(@"\bXBL3\.0\s+x=[^\s\""'<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex Xbl();
    [GeneratedRegex(@"\b(Bearer\s+)[^\s\""'<>;,}]+", RegexOptions.IgnoreCase)]
    private static partial Regex Bearer();
    [GeneratedRegex("(\\\\\"" + Keys + "\\\\\"\\s*:\\s*)\\\\\"(?:\\\\(?!\")|[^\\\\])*\\\\\"", RegexOptions.IgnoreCase)]
    private static partial Regex EscapedJsonValue();
    [GeneratedRegex("(\"" + Keys + "\"\\s*:\\s*)(?:\"(?:\\\\.|[^\"\\\\])*\"|\\[[^\\]]*\\]|[^,}\\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex JsonValue();
    [GeneratedRegex(@"([?&]" + Keys + @"=)[^&\s\""'<>]*", RegexOptions.IgnoreCase)]
    private static partial Regex Query();
    [GeneratedRegex(@"(\b" + Keys + @"\b\s*[:=]\s*)(?:\""[^\""\r\n]*\""|'[^'\r\n]*'|[^\s,;&}]+)", RegexOptions.IgnoreCase)]
    private static partial Regex KeyValue();
    [GeneratedRegex(@"((?:--?|\b)" + Keys + @"(?:\s+|=))(?:\""[^\""\r\n]*\""|'[^'\r\n]*'|[^\s;&]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CommandLine();
}
