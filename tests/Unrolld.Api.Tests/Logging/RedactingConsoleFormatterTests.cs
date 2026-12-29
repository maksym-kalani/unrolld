using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Unrolld.Api.Logging;
using Unrolld.Business.Services;

namespace Unrolld.Api.Tests.Logging;

public class RedactingConsoleFormatterTests
{
    [Theory]
    [InlineData("Password")]
    [InlineData("currentPassword")]
    [InlineData("NEWPASSWORD")]
    [InlineData("Token")]
    [InlineData("AccessToken")]
    [InlineData("RefreshToken")]
    [InlineData("CustomCredential")]
    public void Write_OnSecretField_MasksMessageStateAndScopes(string property)
    {
        // Arrange
        const string secret = "message-secret-canary";
        const string scopeSecret = "scope-secret-canary";
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions
        {
            IncludeScopes = true,
            AdditionalSecretProperties = ["CustomCredential"],
        });
        var sut = new RedactingConsoleFormatter(options);
        var scopes = Substitute.For<IExternalScopeProvider>();
        var scope = new Dictionary<string, object?> { ["IdToken"] = scopeSecret, ["RequestId"] = 7 };
        scopes.When(provider => provider.ForEachScope(Arg.Any<Action<object?, List<object?>>>(), Arg.Any<List<object?>>()))
            .Do(call => call.Arg<Action<object?, List<object?>>>()(scope, call.Arg<List<object?>>()));
        var entry = new LogEntry<KeyValuePair<string, object?>[]>(LogLevel.Warning, "Microsoft.Test", new EventId(12),
            [new("UserId", 42), new(property, secret), new("{OriginalFormat}", "User {UserId:D4}: {{{" + property + "}}}")],
            new InvalidOperationException("Operation failed"), (_, _) => $"User 0042: {{{secret}}}");
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, scopes, writer);

        // Assert
        var output = writer.ToString();
        Assert.DoesNotContain(secret, output);
        Assert.DoesNotContain(scopeSecret, output);
        using var json = JsonDocument.Parse(output);
        var log = json.RootElement;
        Assert.Equal("User 0042: {[REDACTED]}", log.GetProperty("Message").GetString());
        Assert.Equal(42, log.GetProperty("State").GetProperty("UserId").GetInt32());
        Assert.Equal("[REDACTED]", log.GetProperty("State").GetProperty(property).GetString());
        Assert.Equal(7, log.GetProperty("Scopes")[0].GetProperty("RequestId").GetInt32());
        Assert.Equal("[REDACTED]", log.GetProperty("Scopes")[0].GetProperty("IdToken").GetString());
        Assert.Contains("Operation failed", log.GetProperty("Exception").GetString());
    }

    [Theory]
    [InlineData(true, true, "recovery-proof")]
    [InlineData(true, false, "[REDACTED]")]
    [InlineData(false, true, "[REDACTED]")]
    public void Write_OnRecoveryEvent_ExposesOnlyTheFallbackToken(bool categoryMatches, bool eventMatches, string expected)
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions { IncludeScopes = true });
        var sut = new RedactingConsoleFormatter(options);
        var scopes = new LoggerExternalScopeProvider();
        using var scope = scopes.Push(new Dictionary<string, object?> { ["Token"] = "scope-secret" });
        var category = categoryMatches ? typeof(ConsolePasswordResetTokenSender).FullName! : "Other";
        var eventId = eventMatches ? ConsolePasswordResetTokenSender.FallbackEvent : new EventId(12);
        var entry = new LogEntry<KeyValuePair<string, object?>[]>(LogLevel.Information, category, eventId,
            [new("Email", "member@example.test"), new("Token", "recovery-proof"), new("Password", "other-secret"),
                new("{OriginalFormat}", "Recovery for {Email}: {Token}; {Password}")], null, (_, _) => "unused");
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, scopes, writer);

        // Assert
        using var json = JsonDocument.Parse(writer.ToString());
        var state = json.RootElement.GetProperty("State");
        Assert.Equal(expected, state.GetProperty("Token").GetString());
        Assert.Equal("m***@example.test", state.GetProperty("Email").GetString());
        Assert.Equal("[REDACTED]", state.GetProperty("Password").GetString());
        Assert.Equal("[REDACTED]", json.RootElement.GetProperty("Scopes")[0].GetProperty("Token").GetString());
    }

    [Theory]
    [InlineData("RecipientEmail", "maria@example.com", "m***@example.com")]
    [InlineData("RecipientEmail", "m@example.com", "***@example.com")]
    [InlineData("RecipientEmail", "invalid-email-canary", "[REDACTED]")]
    [InlineData("RecipientEmailAddress", "e\u0301@example.com", "***@example.com")]
    [InlineData("RecipientEmailAddress", "e\u0301va@example.com", "é***@example.com")]
    [InlineData("RecipientEmailAddress", "x\u0301@example.com", "***@example.com")]
    [InlineData("RecipientEmailAddress", "x\u0301yz@example.com", "x\u0301***@example.com")]
    [InlineData("RecipientEmailAddress", "\"e\u0301\"@example.com", "***@example.com")]
    public void Write_OnEmailField_MasksLocalPartInMessageAndState(string property, string email, string expected)
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions());
        var sut = new RedactingConsoleFormatter(options);
        var entry = new LogEntry<KeyValuePair<string, object?>[]>(LogLevel.Information, "Unrolld.Notifications", new EventId(1),
            [new(property, email), new("{OriginalFormat}", "Sent to {" + property + "}")],
            null, (_, _) => $"Sent to {email}");
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, null, writer);

        // Assert
        var output = writer.ToString();
        Assert.DoesNotContain(email, output);
        using var json = JsonDocument.Parse(output);
        Assert.Equal($"Sent to {expected}", json.RootElement.GetProperty("Message").GetString());
        Assert.Equal(expected, json.RootElement.GetProperty("State").GetProperty(property).GetString());
    }

    [Fact]
    public void Write_OnUnstructuredState_UsesFormatterAndKeepsMetadata()
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions());
        var sut = new RedactingConsoleFormatter(options);
        var entry = new LogEntry<string>(LogLevel.Debug, "Unrolld.Plain", new EventId(7),
            "plain state", null, (state, _) => "Rendered " + state);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, null, writer);

        // Assert
        using var json = JsonDocument.Parse(writer.ToString());
        var log = json.RootElement;
        Assert.Equal("Rendered plain state", log.GetProperty("Message").GetString());
        Assert.Equal("Debug", log.GetProperty("LogLevel").GetString());
        Assert.Equal("Unrolld.Plain", log.GetProperty("Category").GetString());
        Assert.Equal(7, log.GetProperty("EventId").GetInt32());
        Assert.Equal(JsonValueKind.Null, log.GetProperty("State").ValueKind);
        Assert.Equal(JsonValueKind.Null, log.GetProperty("Timestamp").ValueKind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Write_OnNullMessage_WritesOnlyWhenExceptionExists(bool hasException)
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions { IncludeScopes = true });
        var sut = new RedactingConsoleFormatter(options);
        Action fail = () => throw new InvalidOperationException("diagnostic-canary");
        var exception = hasException ? Assert.Throws<InvalidOperationException>(fail) : null;
        var entry = new LogEntry<object?>(LogLevel.Error, "Unrolld.Empty", new EventId(1),
            null, exception, (_, _) => null!);
        var scopes = Substitute.For<IExternalScopeProvider>();
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, scopes, writer);

        // Assert
        if (hasException)
        {
            using var json = JsonDocument.Parse(writer.ToString());
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("Message").ValueKind);
            Assert.NotEmpty(exception!.StackTrace!);
            Assert.Equal(exception.ToString(), json.RootElement.GetProperty("Exception").GetString());
            Assert.Empty(json.RootElement.GetProperty("Scopes").EnumerateArray());
        }
        else
        {
            Assert.Equal(string.Empty, writer.ToString());
            Assert.Empty(scopes.ReceivedCalls());
        }
    }

    public static TheoryData<object?, string> StateValueCases => new()
    {
        { null, "null" },
        { "visible", "\"visible\"" },
        { true, "true" },
        { ulong.MaxValue, "18446744073709551615" },
        { 1.25m, "1.25" },
        { 1.5d, "1.5" },
        { 2.5f, "2.5" },
        { double.NaN, "\"NaN\"" },
        { float.PositiveInfinity, "\"Infinity\"" },
        { new Version(1, 2), "\"1.2\"" },
        { TimeSpan.FromMinutes(90), "\"01:30:00\"" }
    };

    [Theory]
    [MemberData(nameof(StateValueCases))]
    public void Write_OnSafeStructuredValue_PreservesSupportedTypesOrConvertsToText(object? value, string expectedJson)
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions());
        var sut = new RedactingConsoleFormatter(options);
        var entry = new LogEntry<KeyValuePair<string, object?>[]>(LogLevel.Information, "Unrolld.State", new EventId(1),
            [new("Value", value), new("EmailAddress", 42)], null, (_, _) => "formatter output");
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, null, writer);

        // Assert
        using var json = JsonDocument.Parse(writer.ToString());
        Assert.Equal("formatter output", json.RootElement.GetProperty("Message").GetString());
        var state = json.RootElement.GetProperty("State");
        Assert.Equal(expectedJson, state.GetProperty("Value").GetRawText());
        Assert.Equal(42, state.GetProperty("EmailAddress").GetInt32());
    }

    [Fact]
    public void Write_OnEmptyStructuredState_KeepsEmptyStateAndUsesFormatter()
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions());
        var sut = new RedactingConsoleFormatter(options);
        var entry = new LogEntry<KeyValuePair<string, object?>[]>(LogLevel.Information, "Unrolld.Empty", new EventId(1),
            [], null, (_, _) => "empty state message");
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, null, writer);

        // Assert
        using var json = JsonDocument.Parse(writer.ToString());
        Assert.Equal("empty state message", json.RootElement.GetProperty("Message").GetString());
        Assert.Empty(json.RootElement.GetProperty("State").EnumerateObject());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Write_OnUnavailableOrDisabledScopes_DoesNotReadScopeProvider(bool includeScopes, bool provideScopes)
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions { IncludeScopes = includeScopes });
        var sut = new RedactingConsoleFormatter(options);
        var scopes = Substitute.For<IExternalScopeProvider>();
        var entry = new LogEntry<string>(LogLevel.Information, "Unrolld.Scopes", new EventId(1),
            "message", null, (state, _) => state);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, provideScopes ? scopes : null, writer);

        // Assert
        using var json = JsonDocument.Parse(writer.ToString());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("Scopes").ValueKind);
        Assert.Empty(scopes.ReceivedCalls());
    }

    [Fact]
    public void Write_OnUnstructuredScopes_PreservesScopeTextAndNull()
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions { IncludeScopes = true });
        var sut = new RedactingConsoleFormatter(options);
        var scopes = Substitute.For<IExternalScopeProvider>();
        scopes.When(provider => provider.ForEachScope(Arg.Any<Action<object?, List<object?>>>(), Arg.Any<List<object?>>()))
            .Do(call =>
            {
                var append = call.Arg<Action<object?, List<object?>>>();
                var output = call.Arg<List<object?>>();
                append("visible scope", output);
                append(null, output);
            });
        var entry = new LogEntry<string>(LogLevel.Information, "Unrolld.Scopes", new EventId(1),
            "message", null, (state, _) => state);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, scopes, writer);

        // Assert
        using var json = JsonDocument.Parse(writer.ToString());
        var output = json.RootElement.GetProperty("Scopes");
        Assert.Equal(2, output.GetArrayLength());
        Assert.Equal("visible scope", output[0].GetString());
        Assert.Equal(JsonValueKind.Null, output[1].ValueKind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Write_OnTimestampFormat_UsesConfiguredClockAndFormat(bool useUtc)
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions { TimestampFormat = "O", UseUtcTimestamp = useUtc });
        var sut = new RedactingConsoleFormatter(options);
        var entry = new LogEntry<string>(LogLevel.Information, "Unrolld.Time", new EventId(1),
            "message", null, (state, _) => state);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var before = DateTimeOffset.UtcNow;

        // Act
        sut.Write(entry, null, writer);

        // Assert
        var after = DateTimeOffset.UtcNow;
        using var json = JsonDocument.Parse(writer.ToString());
        var timestamp = DateTimeOffset.ParseExact(json.RootElement.GetProperty("Timestamp").GetString()!,
            "O", CultureInfo.InvariantCulture);
        Assert.InRange(timestamp, before, after);
        Assert.Equal(useUtc ? TimeSpan.Zero : TimeZoneInfo.Local.GetUtcOffset(timestamp), timestamp.Offset);
    }

    [Theory]
    [InlineData(null, "[REDACTED]")]
    [InlineData("Password {Password", "Password {Password")]
    [InlineData("{Password} {Absent}", "[REDACTED] ")]
    public void Write_OnMissingOrInvalidTemplate_UsesRedactionFallback(string? template, string expected)
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions());
        var sut = new RedactingConsoleFormatter(options);
        List<KeyValuePair<string, object?>> state = [new("Password", "secret-canary")];
        if (template is not null)
            state.Add(new("{OriginalFormat}", template));
        var entry = new LogEntry<List<KeyValuePair<string, object?>>>(LogLevel.Warning, "Unrolld.Template", new EventId(1),
            state, null, (_, _) => "secret-canary");
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        sut.Write(entry, null, writer);

        // Assert
        using var json = JsonDocument.Parse(writer.ToString());
        Assert.Equal(expected, json.RootElement.GetProperty("Message").GetString());
        Assert.Equal("[REDACTED]", json.RootElement.GetProperty("State").GetProperty("Password").GetString());
        Assert.DoesNotContain("secret-canary", writer.ToString());
    }
}
