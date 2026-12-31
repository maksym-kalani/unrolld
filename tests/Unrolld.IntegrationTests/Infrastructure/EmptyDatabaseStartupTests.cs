using System.Net;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class EmptyDatabaseStartupTests : IntegrationTestBase
{
    private static readonly string[] SeededRoles = ["Admin", "Moderator", "User"];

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
        Assert.Empty(await db.Users.AsNoTracking().ToListAsync());
        Assert.Equal(SeededRoles, await db.Roles.OrderBy(role => role.Name).Select(role => role.Name).ToArrayAsync());
        Assert.Empty(await db.UserRoles.AsNoTracking().ToListAsync());
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
        Assert.True(db.Model.FindEntityType(typeof(Microsoft.AspNetCore.Identity.IdentityRole<long>))!
            .FindProperty(nameof(Microsoft.AspNetCore.Identity.IdentityRole<long>.ConcurrencyStamp))!.IsConcurrencyToken);
    }
}
