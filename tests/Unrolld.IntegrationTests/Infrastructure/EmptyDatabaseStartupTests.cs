using System.Net;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class EmptyDatabaseStartupTests : IntegrationTestBase
{
    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
            Assert.NotEmpty(await db.Database.GetPendingMigrationsAsync());
        };
    }

    [Fact]
    public async Task Startup_OnDedicatedEmptyDatabase_AppliesEveryProductionMigrationAndSeed()
    {
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.GetAsync("/api/games");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(typeof(long), db.Model.FindEntityType(typeof(Unrolld.Data.Entities.User))!
            .FindProperty(nameof(Unrolld.Data.Entities.User.Id))!.ClrType);
        Assert.Single(await db.Users.AsNoTracking().ToListAsync());
        Assert.Equal(3, await db.Roles.CountAsync());
        Assert.Single(await db.UserRoles.AsNoTracking().ToListAsync());
    }
}
