using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class CredentialLoggingTests : IntegrationTestBase
{
    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Settings["Logging:LogLevel:Default"] = "Trace";
        Environment.Settings["Email:Brevo:Enabled"] = "false";
        Environment.Settings["Email:Brevo:Port"] = "not-a-port";
        Environment.ConfigureServices = services =>
        {
            services.AddSingleton<FormattedLogCapture>();
            services.AddSingleton<ILoggerProvider>(provider => provider.GetRequiredService<FormattedLogCapture>());
        };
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
    public async Task ForgotPassword_OnDisabledBrevoWithInvalidPort_LogsUsableProofButKeepsRecipientMasked()
    {
        // Arrange
        Environment.Settings["Logging:LogLevel:Default"] = "Warning";
        await Environment.RestartAsync();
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
            var notification = Assert.Single(lines, line => line.RootElement.GetProperty("Category").GetString()!.EndsWith("ConsolePasswordResetTokenSender", StringComparison.Ordinal));
            Assert.Equal(nameof(LogLevel.Warning), notification.RootElement.GetProperty("LogLevel").GetString());
            var proof = notification.RootElement.GetProperty("State").GetProperty("Token").GetString();
            Assert.False(notification.RootElement.GetProperty("Message").GetString()!.Contains(actor.Email, StringComparison.Ordinal));
            using var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = actor.Email,
                Token = proof!,
                NewPassword = "OtherPassword1!",
            });
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
            var encodedProof = JsonSerializer.Serialize(proof)[1..^1];
            Assert.Single(capture.Lines, line => line.Contains(encodedProof, StringComparison.Ordinal));
        }
        finally
        {
            foreach (var line in lines)
                line.Dispose();
        }
    }
}
