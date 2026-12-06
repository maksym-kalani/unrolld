using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class MigrationTests : IntegrationTestBase
{
    [Fact]
    public async Task Startup_OnClonedTemplate_PreservesMigrationHistoryAndSeedsAcrossRestart()
    {
        // Arrange
        await using var baseline = Environment.CreateDbContext();
        var seed = await baseline.Users.AsNoTracking().SingleAsync();
        var roles = await baseline.Roles.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        var migrations = (await baseline.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(13, migrations.Length);
        Assert.False(baseline.Database.HasPendingModelChanges());
        Assert.Empty(await baseline.Database.GetPendingMigrationsAsync());
        Assert.Equal(3, roles.Count);
        Assert.Single(await baseline.UserRoles.AsNoTracking().ToListAsync());

        // Act
        await Environment.RestartAsync();
        using var client = Environment.CreateClient();
        using var response = await client.GetAsync("/api/game-systems");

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

public sealed class EmptyDatabaseStartupTests : IntegrationTestBase
{
    private bool _verifiedEmpty;

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
            Assert.Equal(13, (await db.Database.GetPendingMigrationsAsync()).Count());
            _verifiedEmpty = true;
        };
    }

    [Fact]
    public async Task Startup_OnDedicatedEmptyDatabase_AppliesEveryProductionMigrationAndSeed()
    {
        // Arrange
        Assert.True(_verifiedEmpty);
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.GetAsync("/api/game-systems");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(13, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Single(await db.Users.AsNoTracking().ToListAsync());
        Assert.Equal(3, await db.Roles.CountAsync());
        Assert.Single(await db.UserRoles.AsNoTracking().ToListAsync());
        Assert.Single(await db.AdminAvailability.AsNoTracking().ToListAsync());
        Assert.Empty(await db.GameSystems.AsNoTracking().ToListAsync());
    }
}

public sealed class UpgradeStartupTests : IntegrationTestBase
{
    private bool _verifiedPriorSchema;

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync("20260417164642_AddIdentityAndRefreshTokens");
            Assert.Equal(4, (await db.Database.GetAppliedMigrationsAsync()).Count());
            _verifiedPriorSchema = true;
        };
    }

    [Fact]
    public async Task Startup_OnPriorProductionSchema_UpgradesAndSeedsWithoutSeparateMigrationStep()
    {
        // Arrange
        Assert.True(_verifiedPriorSchema);
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.GetAsync("/api/game-systems");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(13, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Single(await db.Users.AsNoTracking().ToListAsync());
        Assert.Equal(3, await db.Roles.CountAsync());
        Assert.Single(await db.AdminAvailability.AsNoTracking().ToListAsync());
    }
}
