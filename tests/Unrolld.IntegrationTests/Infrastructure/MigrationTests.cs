using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class MigrationTests : IntegrationTestBase
{
    [Fact]
    public async Task Migrate_OnAccountCoordinationDowngrade_RejectsBeforeChangingSchemaOrAnonymousHistory()
    {
        // Arrange
        await using (var frontier = Environment.CreateDbContext())
            await frontier.GetService<IMigrator>().MigrateAsync("20261205220943_AccountWriteCoordination");
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        var historyId = Guid.NewGuid();
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.UserBans.Add(new UserBan
            {
                Id = historyId,
                UserId = actor.Id,
                BannedByUserId = actor.Id,
                BannedAt = DateTime.UtcNow.AddDays(-2),
                BannedUntil = DateTime.UtcNow.AddDays(-1),
                Reason = "retained anonymous history"
            });
            await arrange.SaveChangesAsync();
        }
        using var deleted = await client.DeleteAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await using var baseline = Environment.CreateDbContext();
        var migrations = (await baseline.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(12, migrations.Length);
        var users = await baseline.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        var availability = await baseline.AdminAvailability.AsNoTracking().SingleAsync();
        var history = await baseline.UserBans.AsNoTracking().SingleAsync(x => x.Id == historyId);
        Assert.Null(history.UserId);
        Assert.Null(history.BannedByUserId);

        // Act & Assert
        await using (var migrating = Environment.CreateDbContext())
        {
            var exception = await Assert.ThrowsAsync<NotSupportedException>(() => migrating.GetService<IMigrator>()
                .MigrateAsync("20260713173327_AddAppUserDeletedAt"));
            Assert.Equal("Anonymous retained histories cannot restore deleted account identities.", exception.Message);
        }

        // Assert
        await using var db = Environment.CreateDbContext();
        Assert.Equal(migrations, await db.Database.GetAppliedMigrationsAsync());
        Assert.Equal("20261205221403_UniqueNormalizedEmail", Assert.Single(await db.Database.GetPendingMigrationsAsync()));
        var after = await db.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(users.Select(x => x.Id), after.Select(x => x.Id));
        Assert.Equal(users.Select(x => x.WriteRevision), after.Select(x => x.WriteRevision));
        Assert.Equal(users.Select(x => x.SecurityStamp), after.Select(x => x.SecurityStamp));
        var availabilityAfter = await db.AdminAvailability.AsNoTracking().SingleAsync();
        Assert.Equal(availability.Id, availabilityAfter.Id);
        Assert.Equal(availability.Revision, availabilityAfter.Revision);
        var retained = Assert.Single(await db.UserBans.AsNoTracking().ToListAsync());
        Assert.Equal(historyId, retained.Id);
        Assert.Null(retained.UserId);
        Assert.Null(retained.BannedByUserId);
        Assert.Null(retained.UnbannedByUserId);
        Assert.Equal(history.Reason, retained.Reason);
        Assert.Equal(history.BannedAt, retained.BannedAt);
        Assert.Equal(history.BannedUntil, retained.BannedUntil);
        Assert.Equal(history.UnbannedAt, retained.UnbannedAt);
        Assert.False(await db.Users.AsNoTracking().AnyAsync(x => x.Id == actor.Id));
        Assert.False(await db.RefreshTokens.AsNoTracking().AnyAsync(x => x.UserId == actor.Id));
        using var rejected = await client.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(rejected, HttpStatusCode.Unauthorized);
    }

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
