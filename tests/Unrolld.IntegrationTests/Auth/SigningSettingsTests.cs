using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Unrolld.Business.Configuration;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class SigningSettingsTests : IntegrationTestBase
{
    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("key")]
    public async Task Get_OnRealTokenWithChangedValidationSettings_RejectsWithoutManufacturedCredentials(string setting)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        Environment.Settings["Jwt:" + char.ToUpperInvariant(setting[0]) + setting[1..]] =
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        await Environment.RestartAsync();
        using var client = Environment.CreateBearerClient(auth);

        // Act
        using var response = await client.GetAsync("/api/games");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("empty", false, "Production")]
    [InlineData("missing", false, "Production")]
    [InlineData("short", false, "Production")]
    [InlineData("short", false, "Development")]
    [InlineData("development-marker", false, "Production")]
    [InlineData("development-marker", true, "Development")]
    [InlineData("minimum", true, "Production")]
    [InlineData("multibyte-minimum", true, "Production")]
    [InlineData("multibyte-exact-minimum", true, "Production")]
    public async Task Startup_OnSigningKeyGuard_AppliesUtf8ByteBoundaryAndEnvironmentMarkerRule(
        string category, bool valid, string environmentName)
    {
        // Arrange
        string random = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Environment.Settings["environment"] = environmentName;
        Environment.Settings["Jwt:Key"] = category switch
        {
            "empty" => "",
            "missing" => null,
            "short" => random[..31],
            "development-marker" => random + "DeV-kEy",
            "minimum" => random[..32],
            "multibyte-exact-minimum" => random[..30] + "ж",
            _ => random[..31] + "ж"
        };

        // Act & Assert
        if (!valid)
        {
            var failure = await Assert.ThrowsAsync<OptionsValidationException>(Environment.RestartAsync);
            Assert.Equal(typeof(JwtSettings), failure.OptionsType);
            Assert.Contains("Jwt:Key", failure.Message, StringComparison.Ordinal);
            Assert.Contains(category == "development-marker" ? "Development JWT key" : "32 UTF-8 bytes",
                failure.Message, StringComparison.Ordinal);
            Assert.Null(failure.InnerException);
            var key = Environment.Settings["Jwt:Key"];
            if (!string.IsNullOrEmpty(key))
                Assert.False(failure.ToString().Contains(key, StringComparison.Ordinal));
            return;
        }
        await Environment.RestartAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        using var response = await client.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("Key", 31, "32 UTF-8 bytes")]
    [InlineData("AccessTokenExpirationMinutes", 0, "must be positive")]
    [InlineData("RefreshTokenExpirationDays", -1, "must be positive")]
    [InlineData("RefreshTokenExpirationDays", int.MaxValue, "supported date range")]
    public async Task Startup_OnPostConfiguredJwtSettings_ValidatesEffectiveValues(
        string setting, int value, string reason)
    {
        Environment.ConfigureServices = services => services.PostConfigure<JwtSettings>(settings =>
        {
            switch (setting)
            {
                case "Key":
                    settings.Key = new string('k', value);
                    break;
                case "AccessTokenExpirationMinutes":
                    settings.AccessTokenExpirationMinutes = value;
                    break;
                default:
                    settings.RefreshTokenExpirationDays = value;
                    break;
            }
        });

        var failure = await Assert.ThrowsAsync<OptionsValidationException>(Environment.RestartAsync);

        Assert.Equal(typeof(JwtSettings), failure.OptionsType);
        Assert.Contains("Jwt:" + setting, failure.Message, StringComparison.Ordinal);
        Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
    }

    [Theory]
    [InlineData("AccessTokenExpirationMinutes", "0", "must be positive")]
    [InlineData("AccessTokenExpirationMinutes", "-1", "must be positive")]
    [InlineData("AccessTokenExpirationMinutes", "not-an-integer", "valid integer")]
    [InlineData("AccessTokenExpirationMinutes", "2147483648", "valid integer")]
    [InlineData("RefreshTokenExpirationDays", "0", "must be positive")]
    [InlineData("RefreshTokenExpirationDays", "-1", "must be positive")]
    [InlineData("RefreshTokenExpirationDays", "not-an-integer", "valid integer")]
    [InlineData("RefreshTokenExpirationDays", "2147483648", "valid integer")]
    [InlineData("RefreshTokenExpirationDays", "2147483647", "supported date range")]
    public async Task Startup_OnInvalidCredentialLifetime_RejectsBeforeServingRequests(
        string setting, string value, string reason)
    {
        Environment.Settings["Jwt:" + setting] = value;

        var failure = await Assert.ThrowsAsync<OptionsValidationException>(Environment.RestartAsync);

        Assert.Equal(typeof(JwtSettings), failure.OptionsType);
        Assert.Contains("Jwt:" + setting, failure.Message, StringComparison.Ordinal);
        Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
        Assert.False(failure.ToString().Contains(Environment.Settings["Jwt:Key"]!, StringComparison.Ordinal));
        if (reason == "valid integer")
        {
            Assert.False(failure.ToString().Contains(value, StringComparison.Ordinal));
            Assert.DoesNotContain(Environment.Logs.Entries, entry =>
                entry.Message.Contains(value, StringComparison.Ordinal)
                || entry.Exception?.ToString().Contains(value, StringComparison.Ordinal) == true);
        }
    }
}
