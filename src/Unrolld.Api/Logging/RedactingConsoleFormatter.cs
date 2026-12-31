using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using Unrolld.Business.Services;

namespace Unrolld.Api.Logging;

public sealed partial class RedactingConsoleFormatter(IOptionsMonitor<RedactingConsoleFormatterOptions> options)
    : ConsoleFormatter(FormatterName)
{
    public const string FormatterName = "redacting-json";
    private const string OriginalFormat = "{OriginalFormat}";
    private const string Mask = "[REDACTED]";

    private static readonly HashSet<string> SecretProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password", "CurrentPassword", "NewPassword", "ConfirmPassword",
        "Token", "AccessToken", "RefreshToken", "ResetToken", "PasswordResetToken", "IdToken",
    };

    /// <inheritdoc />
    public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider, TextWriter textWriter)
    {
        var settings = options.CurrentValue;
        var isRecoveryFallback = logEntry.Category == typeof(ConsolePasswordResetTokenSender).FullName
            && logEntry.EventId == ConsolePasswordResetTokenSender.FallbackEvent;
        var state = ReadProperties(logEntry.State, settings, out var redacted, isRecoveryFallback);
        var message = redacted
            ? RenderRedactedMessage(state!)
            : logEntry.Formatter(logEntry.State, logEntry.Exception);
        if (message is null && logEntry.Exception is null)
            return;

        List<object?>? scopes = null;
        if (settings.IncludeScopes && scopeProvider is not null)
        {
            scopes = [];
            scopeProvider.ForEachScope((scope, output) =>
            {
                var properties = ReadProperties(scope, settings, out _);
                output.Add(properties is null ? scope?.ToString() : properties);
            }, scopes);
        }

        var now = settings.UseUtcTimestamp ? DateTimeOffset.UtcNow : DateTimeOffset.Now;
        textWriter.WriteLine(JsonSerializer.Serialize(new
        {
            Timestamp = settings.TimestampFormat is { } format ? now.ToString(format, CultureInfo.InvariantCulture) : null,
            LogLevel = logEntry.LogLevel.ToString(),
            logEntry.Category,
            EventId = logEntry.EventId.Id,
            Message = message,
            State = state,
            Exception = logEntry.Exception?.ToString(),
            Scopes = scopes,
        }));
    }

    private static Dictionary<string, object?>? ReadProperties(
        object? state, RedactingConsoleFormatterOptions settings, out bool redacted, bool showRecoveryToken = false)
    {
        redacted = false;
        if (state is not IEnumerable<KeyValuePair<string, object?>> fields)
            return null;

        var properties = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in fields)
        {
            if ((!showRecoveryToken || !string.Equals(name, "Token", StringComparison.OrdinalIgnoreCase))
                && (SecretProperties.Contains(name) || settings.AdditionalSecretProperties.Contains(name, StringComparer.OrdinalIgnoreCase)))
            {
                properties[name] = Mask;
                redacted = true;
            }
            else if (value is string email && (name.EndsWith("Email", StringComparison.OrdinalIgnoreCase)
                     || name.EndsWith("EmailAddress", StringComparison.OrdinalIgnoreCase)))
            {
                properties[name] = MaskEmail(email);
                redacted = true;
            }
            else
            {
                properties[name] = value switch
                {
                    null or string or bool or byte or sbyte or short or ushort or int or uint or long or ulong or decimal
                        or Guid or DateTime or DateTimeOffset => value,
                    double number when double.IsFinite(number) => number,
                    float number when float.IsFinite(number) => number,
                    _ => Convert.ToString(value, CultureInfo.InvariantCulture),
                };
            }
        }
        return properties;
    }

    private static string MaskEmail(string email)
    {
        if (!MailAddress.TryCreate(email, out var address))
            return Mask;

        var localPart = address.User.Trim('"');
        var firstCharacter = StringInfo.GetNextTextElement(localPart);
        return $"{(firstCharacter.Length < localPart.Length ? firstCharacter : "")}***@{address.Host}";
    }

    private static string RenderRedactedMessage(Dictionary<string, object?> state)
    {
        if (state.GetValueOrDefault(OriginalFormat) is not string template)
            return Mask;

        var values = new List<object?>();
        var format = NamedPlaceholder().Replace(template, match =>
        {
            var name = match.Groups["name"];
            if (!name.Success)
                return match.Value;

            var index = values.Count;
            values.Add(state.GetValueOrDefault(name.Value));
            return "{" + index.ToString(CultureInfo.InvariantCulture);
        });

        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, values.ToArray());
        }
        catch (FormatException)
        {
            return template;
        }
    }

    [GeneratedRegex(@"\{\{|\{(?<name>[^{}:,]+)", RegexOptions.CultureInvariant)]
    private static partial Regex NamedPlaceholder();
}
