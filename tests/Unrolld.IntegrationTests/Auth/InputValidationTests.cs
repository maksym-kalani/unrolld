using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Unrolld.Business.Models.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class InputValidationTests : IntegrationTestBase
{
    private readonly QueryProbe _probe = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_probe);
        Environment.ConfigureServices = services =>
        {
            foreach (var job in services.Where(service => service.ServiceType == typeof(IHostedService)
                && service.ImplementationType?.Name is "CampaignSessionGenerationJob" or "YearlyRecapJob").ToArray())
                services.Remove(job);
        };
    }

    public static TheoryData<string, string, string, HttpStatusCode> Cases => new()
    {
        { "register", "UserName", "maximum", HttpStatusCode.Created },
        { "register", "UserName", "long", HttpStatusCode.BadRequest },
        { "register", "UserName", "empty", HttpStatusCode.BadRequest },
        { "register", "UserName", "blank", HttpStatusCode.BadRequest },
        { "register", "UserName", "nul", HttpStatusCode.BadRequest },
        { "register", "Email", "maximum", HttpStatusCode.Created },
        { "register", "Email", "long", HttpStatusCode.BadRequest },
        { "register", "Email", "empty", HttpStatusCode.BadRequest },
        { "register", "Email", "nul", HttpStatusCode.BadRequest },
        { "register", "Email", "invalid", HttpStatusCode.BadRequest },
        { "login", "UserName", "maximum", HttpStatusCode.Unauthorized },
        { "login", "UserName", "long", HttpStatusCode.BadRequest },
        { "login", "UserName", "empty", HttpStatusCode.BadRequest },
        { "login", "UserName", "nul", HttpStatusCode.BadRequest },
        { "forgot-password", "Email", "maximum", HttpStatusCode.OK },
        { "forgot-password", "Email", "long", HttpStatusCode.BadRequest },
        { "forgot-password", "Email", "empty", HttpStatusCode.BadRequest },
        { "forgot-password", "Email", "nul", HttpStatusCode.BadRequest },
        { "forgot-password", "Email", "invalid", HttpStatusCode.BadRequest },
        { "reset-password", "Email", "maximum", HttpStatusCode.BadRequest },
        { "reset-password", "Email", "long", HttpStatusCode.BadRequest },
        { "reset-password", "Email", "empty", HttpStatusCode.BadRequest },
        { "reset-password", "Email", "nul", HttpStatusCode.BadRequest },
        { "reset-password", "Email", "invalid", HttpStatusCode.BadRequest },
        { "reset-password", "Token", "empty", HttpStatusCode.BadRequest },
        { "reset-password", "Token", "nul", HttpStatusCode.BadRequest },
        { "refresh", "RefreshToken", "empty", HttpStatusCode.BadRequest },
        { "refresh", "RefreshToken", "nul", HttpStatusCode.BadRequest }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Post_OnMappedAuthInput_ValidatesBoundaryWithoutTruncationOrUnexpectedWrites(
        string route, string field, string category, HttpStatusCode expected)
    {
        // Arrange
        using var client = Environment.CreateClient();
        var register = AccountAccessTests.Registration();
        int length = category == "long" ? 257 : 256;
        string value = category switch
        {
            "empty" => "",
            "blank" => "  ",
            "nul" => "bad\0text",
            "invalid" => "not-an-email",
            _ => field == "Email" ? new string('e', length - "@example.test".Length) + "@example.test" : new string('u', length)
        };
        string name = field == "UserName" ? value : register.UserName;
        string email = field == "Email" ? value : register.Email;
        int reads = _probe.Reads;

        // Act
        using var response = route switch
        {
            "register" => await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest { UserName = name, Email = email, Password = register.Password }),
            "login" => await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = name, Password = register.Password }),
            "forgot-password" => await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = email }),
            "reset-password" => await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = email,
                Token = field == "Token" ? value : "invalid-proof",
                NewPassword = register.Password
            }),
            _ => await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = value })
        };

        // Assert
        Assert.Equal(expected, response.StatusCode);
        if (expected is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            await HttpAssert.ProblemAsync(response, expected);
        if (category != "maximum")
            Assert.Equal(reads, _probe.Reads);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(expected == HttpStatusCode.Created ? 1 : 0, await db.Users.AsNoTracking().CountAsync());
        Assert.Equal(expected == HttpStatusCode.Created ? 1 : 0, await db.RefreshTokens.AsNoTracking().CountAsync());
        if (expected == HttpStatusCode.Created)
        {
            var stored = await db.Users.AsNoTracking().SingleAsync(x => x.UserName == name);
            Assert.Equal(name, stored.UserName);
            Assert.Equal(email, stored.Email);
        }
    }
}
