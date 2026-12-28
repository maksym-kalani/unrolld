using System.Net;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class SeedTests : IntegrationTestBase
{
    [Fact]
    public async Task Startup_OnClonedTemplate_PreservesMigrationHistoryAndSeedsAcrossRestart()
    {
        // Arrange
        await using var baseline = Environment.CreateDbContext();
        var seed = await baseline.Users.AsNoTracking().SingleAsync();
        var roles = await baseline.Roles.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        var migrations = (await baseline.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Empty(await baseline.Database.GetPendingMigrationsAsync());
        Assert.Equal(3, roles.Count);
        Assert.Single(await baseline.UserRoles.AsNoTracking().ToListAsync());

        // Act
        await Environment.RestartAsync();
        using var client = Environment.CreateClient();
        using var response = await client.GetAsync("/api/games");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync();
        Assert.Equal(seed.Id, after.Id);
        Assert.Equal(seed.UserName, after.UserName);
        Assert.Equal(seed.Email, after.Email);
        Assert.True(seed.PasswordHash == after.PasswordHash);
        Assert.True(seed.SecurityStamp == after.SecurityStamp);
        Assert.Equal(seed.CreatedAt, after.CreatedAt);
        Assert.Equal(roles.Select(x => x.Name), await db.Roles.AsNoTracking().OrderBy(x => x.Id).Select(x => x.Name).ToListAsync());
        Assert.Equal(migrations, await db.Database.GetAppliedMigrationsAsync());
        Assert.Single(await db.UserRoles.AsNoTracking().ToListAsync());
    }
}
