using System.Net;
using System.Security.Cryptography;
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
    [InlineData("empty", false)]
    [InlineData("missing", false)]
    [InlineData("short", false)]
    [InlineData("development-marker", false)]
    [InlineData("minimum", true)]
    [InlineData("multibyte-minimum", true)]
    public async Task Startup_OnSigningKeyGuard_AppliesProductionCharacterBoundaryAndMarkerRule(string category, bool valid)
    {
        // Arrange
        string random = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Environment.Settings["Jwt:Key"] = category switch
        {
            "empty" => "",
            "missing" => null,
            "short" => random[..31],
            "development-marker" => random + "DeV-kEy",
            "minimum" => random[..32],
            _ => random[..31] + "ж"
        };

        // Act & Assert
        if (!valid)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(Environment.RestartAsync);
            return;
        }
        await Environment.RestartAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        using var response = await client.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
