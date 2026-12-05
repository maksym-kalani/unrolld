using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using NSubstitute;
using Unrolld.Api.Helpers;
using Unrolld.Api.Logging;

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
    public void Write_WithSecretField_MasksMessageStateAndScopes(string property)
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
        var formatter = new RedactingConsoleFormatter(options);
        var scopes = new LoggerExternalScopeProvider();
        using var scope = scopes.Push(new Dictionary<string, object?> { ["IdToken"] = scopeSecret, ["RequestId"] = 7 });
        var entry = new LogEntry<KeyValuePair<string, object?>[]>(LogLevel.Warning, "Microsoft.Test", new EventId(12),
            [new("UserId", 42), new(property, secret), new("{OriginalFormat}", "User {UserId:D4}: {{{" + property + "}}}")],
            new InvalidOperationException("Operation failed"), (_, _) => $"User 0042: {{{secret}}}");
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        formatter.Write(entry, scopes, writer);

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
    [InlineData("maria@example.com", "m***@example.com")]
    [InlineData("m@example.com", "***@example.com")]
    [InlineData("invalid-email-canary", "[REDACTED]")]
    public void Write_WithEmailField_MasksLocalPartInMessageAndState(string email, string expected)
    {
        // Arrange
        var options = Substitute.For<IOptionsMonitor<RedactingConsoleFormatterOptions>>();
        options.CurrentValue.Returns(new RedactingConsoleFormatterOptions());
        var formatter = new RedactingConsoleFormatter(options);
        var entry = new LogEntry<KeyValuePair<string, object?>[]>(LogLevel.Information, "Unrolld.Notifications", new EventId(1),
            [new("RecipientEmail", email), new("{OriginalFormat}", "Sent to {RecipientEmail}")],
            null, (_, _) => $"Sent to {email}");
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        // Act
        formatter.Write(entry, null, writer);

        // Assert
        var output = writer.ToString();
        Assert.DoesNotContain(email, output);
        using var json = JsonDocument.Parse(output);
        Assert.Equal($"Sent to {expected}", json.RootElement.GetProperty("Message").GetString());
        Assert.Equal(expected, json.RootElement.GetProperty("State").GetProperty("RecipientEmail").GetString());
    }

    [Theory]
    [InlineData("Production", true)]
    [InlineData("Development", false)]
    [InlineData("Staging", false)]
    public async Task AddProductionConsoleLogging_OnEnvironment_SelectsFormatterOnlyInProduction(string environment, bool enabled)
    {
        // Arrange
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Logging:Console:FormatterOptions:AdditionalSecretProperties:0"] = "DeviceToken",
        });

        // Act
        builder.AddProductionConsoleLogging();
        await using var app = builder.Build();

        // Assert
        var options = app.Services.GetRequiredService<IOptionsMonitor<ConsoleLoggerOptions>>().CurrentValue;
        Assert.Equal(enabled, options.FormatterName == RedactingConsoleFormatter.FormatterName);
        if (enabled)
        {
            Assert.IsType<ConsoleLoggerProvider>(Assert.Single(app.Services.GetServices<ILoggerProvider>()));
            var formatterOptions = app.Services.GetRequiredService<IOptionsMonitor<RedactingConsoleFormatterOptions>>().CurrentValue;
            Assert.Contains("DeviceToken", formatterOptions.AdditionalSecretProperties);
        }
    }
}
