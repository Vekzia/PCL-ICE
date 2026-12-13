using System;
using System.Collections.Generic;
using System.Text;
using PCL.Core.App.Localization;
using PCL.Core.Utils.Diagnostics;

namespace PCL.Core.Logging;

/// <summary>将异常信息格式化为面向用户的消息，同时不改变原始的失败原因。</summary>
public static partial class ExceptionDetails
{
    private const int MaxSingleMessageLength = 4096;
    private const int MaxCombinedMessageLength = 8192;
    private const int MaxDialogSummaryLength = 4096;
    private const int MaxDialogDetailsLength = 8192;
    private const int MaxDialogStackFrames = 20;
    private const int MaxDialogStackContextFrames = 8;

    /// <summary>返回异常链中去重后的消息，从最外层异常依次到内部异常。</summary>
    public static string GetUserReason(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var messages = new List<string>();
        var seenMessages = new HashSet<string>(StringComparer.Ordinal);
        var current = exception;

        for (var depth = 0;
             current is not null && depth < 32;
             depth++, current = current.InnerException)
        {
            var message = current.Message?.Trim();
            if (string.IsNullOrWhiteSpace(message))
                continue;

            message = _TruncateForUser(_RedactSensitiveText(message));
            if (seenMessages.Add(message))
                messages.Add(message);
        }

        var result = string.Join(Environment.NewLine, messages);
        return _TruncateForUser(result, MaxCombinedMessageLength);
    }

    private static string _TruncateForUser(string text, int? maxLength = null)
    {
        var limit = maxLength ?? MaxSingleMessageLength;
        return text.Length <= limit
            ? text
            : text[..limit] + Environment.NewLine + "…";
    }

    private static string _RedactSensitiveText(string text) => CredentialRedactor.Redact(text);

    public static string GetDebugDetails(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return CredentialRedactor.Redact(exception.ToString());
    }

    public static string Compose(string summary, Exception? exception = null)
    {
        return Compose(summary, exception is null ? null : GetDebugDetails(exception));
    }

    public static string ComposeForDialog(string summary, Exception? exception = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        return exception is null
            ? CredentialRedactor.Redact(summary)
            : Compose(summary, GetDialogDetails(exception));
    }

    internal static string GetDialogDetails(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        try
        {
            var reason = _TruncateForUser(GetUserReason(exception), MaxDialogSummaryLength);
            var builder = new StringBuilder();
            builder.Append(exception.GetType().FullName ?? exception.GetType().Name);
            if (!string.IsNullOrWhiteSpace(reason))
                builder.Append(": ").Append(reason);

            var frames = StackHelper.GetExceptionStack(
                exception);

            if (frames.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine();
                foreach (var frame in frames)
                    builder.Append("   at ").AppendLine(frame);
            }

            return _TruncateForUser(CredentialRedactor.Redact(builder.ToString().TrimEnd()), MaxDialogDetailsLength);
        }
        catch (Exception)
        {
            var fallback = exception.Message;
            if (string.IsNullOrWhiteSpace(fallback))
                fallback = exception.GetType().FullName ?? exception.GetType().Name;
            return _TruncateForUser(CredentialRedactor.Redact(fallback), MaxDialogDetailsLength);
        }
    }

    public static string Compose(string summary, string? details)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);

        return string.IsNullOrWhiteSpace(details)
            ? CredentialRedactor.Redact(summary)
            : CredentialRedactor.Redact(Lang.Text("SystemDialog.Error.Detail.WithException", summary.TrimEnd(), details));
    }
}