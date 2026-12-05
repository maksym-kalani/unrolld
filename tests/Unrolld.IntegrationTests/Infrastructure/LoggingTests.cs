using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class LoggingTests : IntegrationTestBase
{
    private readonly string _secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Settings["Logging:LogLevel:Default"] = "Trace";
        Environment.Settings["Logging:Console:FormatterOptions:IncludeScopes"] = "true";
        Environment.Settings["Logging:Console:FormatterOptions:AdditionalSecretProperties:0"] = "ExtraSecret";
        Environment.ConfigureServices = services =>
        {
            services.AddSingleton<FormattedLogCapture>();
            services.AddSingleton<ILoggerProvider>(provider => provider.GetRequiredService<FormattedLogCapture>());
            services.AddSingleton<IStartupFilter>(new LogProbe(_secret));
        };
    }

    [Fact]
    public async Task Request_OnProductionStructuredLogging_MasksMessagesStateScopesAndRetainsDiagnostics()
    {
        // Arrange
        using var client = Environment.CreateClient();
        var captured = Environment.Services.GetRequiredService<FormattedLogCapture>();

        // Act
        using var response = await client.GetAsync("/integration/log-probe");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
        Assert.Equal("redacting-json", captured.FormatterName);
        var entries = captured.Lines.Select(line => JsonDocument.Parse(line)).ToList();
        try
        {
            var probe = entries.Where(document => document.RootElement.GetProperty("Category").GetString() == "Integration.LogProbe").ToList();
            Assert.Equal(5, probe.Count);
            foreach (var document in probe)
            {
                var root = document.RootElement;
                Assert.False(root.GetRawText().Contains(_secret, StringComparison.Ordinal));
                var state = root.GetProperty("State");
                string[] secretNames = ["Password", "CurrentPassword", "NewPassword", "ConfirmPassword", "Token", "AccessToken", "RefreshToken", "ResetToken", "PasswordResetToken", "IdToken", "ExtraSecret"];
                foreach (string name in secretNames)
                    Assert.True(state.GetProperty(name).GetString() == "[REDACTED]");
                Assert.Equal("r***@example.test", state.GetProperty("Email").GetString());
                Assert.True(state.GetProperty("InvalidEmail").GetString() == "[REDACTED]");
                Assert.Equal("***@example.test", state.GetProperty("ShortEmail").GetString());
                Assert.Contains(root.GetProperty("Scopes").EnumerateArray(), scope =>
                    scope.ValueKind == JsonValueKind.Object && scope.TryGetProperty("CurrentPassword", out var value)
                    && value.GetString() == "[REDACTED]");
            }
            var diagnostic = Assert.Single(probe, document => document.RootElement.GetProperty("LogLevel").GetString() == "Error");
            Assert.Contains("safe-inner-diagnostic", diagnostic.RootElement.GetProperty("Exception").GetString(), StringComparison.Ordinal);
        }
        finally
        {
            foreach (var document in entries)
                document.Dispose();
        }
    }

    [Fact]
    public async Task RegisterAndRefresh_OnDebugLogging_MasksSupportedHttpCredentialFields()
    {
        // Arrange
        using var client = Environment.CreateClient();
        var registration = Auth.AccountAccessTests.Registration();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", registration);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });

        // Assert
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var next = await refresh.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(next);
        var captured = Environment.Services.GetRequiredService<FormattedLogCapture>();
        var bodies = Environment.Logs.Entries.Where(entry => entry.Category.EndsWith("RequestLoggingMiddleware", StringComparison.Ordinal)
            && entry.Message.Contains("body:", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(bodies);
        Assert.Contains(bodies, entry => entry.Message.Contains("***", StringComparison.Ordinal));
        foreach (string value in new[] { registration.Password, auth.AccessToken, auth.RefreshToken, next.AccessToken, next.RefreshToken })
        {
            bool bodyLeak = bodies.Any(entry => entry.Message.Contains(value, StringComparison.Ordinal));
            bool consoleLeak = captured.Lines.Any(line => line.Contains(value, StringComparison.Ordinal));
            Assert.False(bodyLeak, "HTTP credential logging must be masked.");
            Assert.False(consoleLeak, "Console credential logging must be masked.");
        }
    }

    [Fact]
    public async Task ForgotPassword_OnProductionNotifier_MasksRealRecoveryProofInConsoleOutput()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = actor.Email });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var capture = Environment.Services.GetRequiredService<FormattedLogCapture>();
        var lines = capture.Lines.Select(line => JsonDocument.Parse(line)).ToList();
        try
        {
            var notification = Assert.Single(lines, line => line.RootElement.GetProperty("Category").GetString()!.EndsWith("ConsoleNotificationService", StringComparison.Ordinal));
            Assert.True(notification.RootElement.GetProperty("State").GetProperty("Token").GetString() == "[REDACTED]");
            Assert.False(notification.RootElement.GetProperty("Message").GetString()!.Contains(actor.Email, StringComparison.Ordinal));
        }
        finally
        {
            foreach (var line in lines)
                line.Dispose();
        }
    }

    private sealed class LogProbe(string secret) : IStartupFilter
    {
        /// <inheritdoc />
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Use(async (context, continuation) =>
            {
                if (context.Request.Path == "/integration/log-probe")
                {
                    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Integration.LogProbe");
                    using var scope = logger.BeginScope(new Dictionary<string, object?>
                    {
                        ["CurrentPassword"] = secret,
                        ["pAsSwOrD"] = secret,
                        ["RefreshToken"] = secret,
                        ["ActorEmailAddress"] = "recipient@example.test"
                    });
                    foreach (var level in new[] { LogLevel.Trace, LogLevel.Debug, LogLevel.Information, LogLevel.Warning, LogLevel.Error })
                    {
                        logger.Log(level, new InvalidOperationException("safe-diagnostic", new IOException("safe-inner-diagnostic")),
                            "Probe {Password} {CurrentPassword} {NewPassword} {ConfirmPassword} {Token} {AccessToken} {RefreshToken} {ResetToken} {PasswordResetToken} {IdToken} {ExtraSecret} {Email} {InvalidEmail} {ShortEmail}",
                            secret, secret, secret, secret, secret, secret, secret, secret, secret, secret, secret,
                            "recipient@example.test", "not-an-email", "r@example.test");
                    }
                }
                await continuation();
            });
        };
    }
}

public sealed class DefaultLoggingTests : IntegrationTestBase
{
    [Fact]
    public void Logging_OnProductionDefaults_SelectsInformationWithoutCategorySuppression()
    {
        // Arrange
        var logger = Environment.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Integration.DefaultProbe");

        // Act & Assert
        Assert.True(logger.IsEnabled(LogLevel.Information));
        Assert.False(logger.IsEnabled(LogLevel.Debug));
        var formatters = Environment.Services.GetServices<Microsoft.Extensions.Logging.Console.ConsoleFormatter>();
        Assert.Contains(formatters, formatter => formatter.Name == "redacting-json");
    }
}

public sealed class DevelopmentLoggingTests : IntegrationTestBase
{
    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Settings["environment"] = "Development";
        Environment.ConfigureServices = services =>
        {
            services.AddSingleton<FormattedLogCapture>();
            services.AddSingleton<ILoggerProvider>(provider => provider.GetRequiredService<FormattedLogCapture>());
        };
    }

    [Fact]
    public async Task Request_OnDevelopmentRuntime_UsesDebugAndNonProductionConsoleFormat()
    {
        // Arrange
        using var client = Environment.CreateClient();
        var logger = Environment.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Integration.DevelopmentProbe");

        // Act
        using var response = await client.GetAsync("/api/game-systems");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.True(logger.IsEnabled(LogLevel.Debug));
        var capture = Environment.Services.GetRequiredService<FormattedLogCapture>();
        Assert.Equal("simple", capture.FormatterName);
        Assert.Contains(capture.Lines, line => line.Contains("info:", StringComparison.Ordinal));
        Assert.Contains(Environment.Logs.Entries, entry => entry.Level == LogLevel.Debug);
    }
}
