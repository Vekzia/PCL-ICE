using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.Logging;

namespace PCL.Core.Test.Logging;

[TestClass]
public sealed class LauncherCredentialFilterTest
{
    [TestMethod]
    public void LaunchScriptCredentialsAreFullyMaskedIncludingKnownUnlabelledToken()
    {
        const string token = "SCRIPT_CANARY_AT_44";
        var script = "@echo off\r\njava --accessToken \"" + token + "\" --refresh-token SCRIPT_CANARY_RT_45\r\nrem " + token;
        var output = SensitiveDataFilter.FilterAccessToken(script, '*', token);
        Assert.IsFalse(output.Contains("SCRIPT_CANARY", StringComparison.Ordinal), output);
        StringAssert.Contains(output, "java --accessToken " + CredentialRedactor.Replacement);
        StringAssert.Contains(output, "rem " + CredentialRedactor.Replacement);
    }
}
