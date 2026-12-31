using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class SeedTests : IntegrationTestBase
{
    private static readonly string[] SeededRoles = ["Admin", "Moderator", "User"];

    [Fact]
    public async Task Startup_OnRoleOnlySeeds_PreservesRegisteredAdminAndCredentialsAcrossRestart()
    {
        // Arrange
        await using var baseline = Environment.CreateDbContext();
        Assert.Empty(await baseline.Users.AsNoTracking().ToListAsync());
        Assert.Empty(await baseline.UserRoles.AsNoTracking().ToListAsync());
        var roles = await baseline.Roles.AsNoTracking().OrderBy(role => role.Id).ToListAsync();
        Assert.Equal(SeededRoles, roles.Select(role => role.Name).Order());
        var migrations = (await baseline.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Empty(await baseline.Database.GetPendingMigrationsAsync());
        var request = AccountAccessTests.Registration();
        using var registrationClient = Environment.CreateClient();
        using var registration = await registrationClient.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var auth = await registration.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        var before = await baseline.Users.AsNoTracking().SingleAsync();
        var membership = await baseline.UserRoles.AsNoTracking().SingleAsync();

        // Act
        await Environment.RestartAsync();
        using var client = Environment.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = request.UserName,
            Password = request.Password
        });
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        using var bearer = Environment.CreateBearerClient(auth);
        using var read = await bearer.GetAsync("/api/games");
        using var later = await client.PostAsJsonAsync("/api/auth/register", AccountAccessTests.Registration());

        // Assert
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Created, later.StatusCode);
        var ordinary = await later.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(ordinary);
        Assert.Equal("User", new JwtSecurityTokenHandler().ReadJwtToken(ordinary.AccessToken)
            .Claims.Single(claim => claim.Type == ClaimTypes.Role).Value);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(user => user.Id == before.Id);
        Assert.Equal(before.UserName, after.UserName);
        Assert.Equal(before.Email, after.Email);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.CreatedAt, after.CreatedAt);
        Assert.Equal(membership.RoleId, (await db.UserRoles.AsNoTracking().SingleAsync(role => role.UserId == before.Id)).RoleId);
        Assert.Equal(roles.Select(role => role.Name), await db.Roles.OrderBy(role => role.Id).Select(role => role.Name).ToListAsync());
        Assert.Equal(migrations, await db.Database.GetAppliedMigrationsAsync());
    }
}
