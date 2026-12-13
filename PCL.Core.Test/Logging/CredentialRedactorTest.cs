using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.Logging;

namespace PCL.Core.Test.Logging;

[TestClass]
public sealed class CredentialRedactorTest
{
    [TestMethod]
    public void EveryCredentialShapeIsFullyRemovedFromAllDiagnosticSinks()
    {
        string[] samples =
        [
            "{\"accessToken\":\"SYNTHETIC_SECRET_00\",\"refresh_token\":\"SYNTHETIC_SECRET_01\",\"password\":\"SYNTHETIC_SECRET_02\"}",
            "https://example.test/callback?code=SYNTHETIC_SECRET_03&refresh_token=SYNTHETIC_SECRET_04&state=public-state",
            "Authorization: Bearer SYNTHETIC_SECRET_05",
            "java --accessToken SYNTHETIC_SECRET_06 --refresh-token=\"SYNTHETIC_SECRET_07\" --password 'SYNTHETIC_SECRET_08'",
            "XBL3.0 x=SYNTHETIC_SECRET_09;SYNTHETIC_SECRET_10",
            "{\"XstsToken\":\"SYNTHETIC_SECRET_11\",\"RpsTicket\":\"d=SYNTHETIC_SECRET_12\",\"UserTokens\":[\"SYNTHETIC_SECRET_13\"]}",
            "{\\\"refresh_token\\\":\\\"SYNTHETIC_SECRET_20\\\"}",
            "password=SYNTHETIC_SECRET_14; id_token=SYNTHETIC_SECRET_15; code_verifier=SYNTHETIC_SECRET_16",
            "{\"code\":\"SYNTHETIC_SECRET_17\",\"token\":\"SYNTHETIC_SECRET_18\"}",
            "?access_token=SYNTHETIC_SECRET_19&password=SYNTHETIC_SECRET_20"
        ];
        foreach (var sample in samples)
        {
            var error = new InvalidOperationException(sample, new Exception(sample));
            var entry = new LogEntry { Level = LogLevel.Error, Message = sample, Exception = error, SourceName = sample, ThreadName = sample };
            var builder = new StringBuilder("existing-prefix\n");
            LogEntryFormatter.Append(builder, in entry);
            string[] outputs = [CredentialRedactor.Redact(sample), ExceptionDetails.GetUserReason(error), ExceptionDetails.GetDebugDetails(error), ExceptionDetails.GetDialogDetails(error), LogEntryFormatter.Format(entry), builder.ToString()];
            foreach (var output in outputs)
            {
                Assert.IsFalse(output.Contains("SYNTHETIC_SECRET", StringComparison.Ordinal), output);
                StringAssert.Contains(output, CredentialRedactor.Replacement);
            }
        }
    }

    [TestMethod]
    public async Task ActualLogFilesContainNoCredentialCanary()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pcl-redaction-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using (var logger = new Logger(new LoggerConfiguration(directory, AutoDeleteOldFile: false)))
            {
                logger.Info("{\"access_token\":\"CANARY_AT_7d01\",\"refreshToken\":\"CANARY_RT_7d02\",\"password\":\"CANARY_PW_7d03\"}");
                logger.Error("java --accessToken CANARY_ARG_7d04 https://example.test/callback?code=CANARY_CODE_7d05");
            }
            var files = Directory.GetFiles(directory, "*.log");
            Assert.IsGreaterThan(0, files.Length);
            var output = string.Join("\n", await Task.WhenAll(files.Select(file => File.ReadAllTextAsync(file))));
            Assert.IsFalse(output.Contains("CANARY_", StringComparison.Ordinal), output);
            StringAssert.Contains(output, CredentialRedactor.Replacement);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestMethod]
    public void ShortKnownTokensAndEscapedSecretsAreFullyRemoved()
    {
        Assert.AreEqual("[redacted] [redacted]", CredentialRedactor.Redact("abc a%2Fb%2Bc", ["abc", "a/b+c"]));
        Assert.AreEqual("public-state=unchanged", CredentialRedactor.Redact("public-state=unchanged"));
    }
}
