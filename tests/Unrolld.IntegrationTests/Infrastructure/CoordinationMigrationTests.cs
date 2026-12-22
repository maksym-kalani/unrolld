using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class CoordinationMigrationTests : IntegrationTestBase
{
    private const string PreviousFrontier = "20261205220943_AccountWriteCoordination";
    private string _before = "";

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousFrontier);
            Assert.Equal(12, (await db.Database.GetAppliedMigrationsAsync()).Count());
            Assert.True(await HasAvailabilityTableAsync(db));
            var user = await db.Users.SingleAsync();
            db.RefreshTokens.Add(new RefreshToken
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Token = new string('a', 64),
                CreatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddDays(1)
            });
            db.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = null,
                BannedByUserId = null,
                UnbannedByUserId = null,
                BannedAt = DateTime.UtcNow.AddDays(-2),
                BannedUntil = DateTime.UtcNow.AddDays(-1),
                UnbannedAt = DateTime.UtcNow.AddDays(-1),
                Reason = "retained anonymous content",
                UnbanReason = "retained anonymous lift"
            });
            await db.SaveChangesAsync();
            _before = await ReadStateAsync(db);
        };
    }

    [Fact]
    public async Task Migrate_OnPreviousFrontier_UpgradesDowngradesAndReupgradesWithoutChangingRetainedData()
    {
        // Arrange
        await using (var upgraded = Environment.CreateDbContext())
        {
            Assert.Equal(16, (await upgraded.Database.GetAppliedMigrationsAsync()).Count());
            Assert.Empty(await upgraded.Database.GetPendingMigrationsAsync());
            Assert.False(await HasAvailabilityTableAsync(upgraded));
            Assert.False(upgraded.Database.HasPendingModelChanges());
            Assert.True(_before == await ReadStateAsync(upgraded));
        }

        await using (var removal = Environment.CreateDbContext())
        {
            await removal.GetService<IMigrator>().MigrateAsync("20261221195039_RemoveAdminAvailability");
            Assert.Equal(13, (await removal.Database.GetAppliedMigrationsAsync()).Count());
            Assert.Collection(await removal.Database.GetPendingMigrationsAsync(),
                migration => Assert.Equal("20261221202550_AddGameSystemSoftDelete", migration),
                migration => Assert.Equal("20261221215322_AddGameSystemReviews", migration),
                migration => Assert.EndsWith("_RemoveAccountWriteRevision", migration, StringComparison.Ordinal));
            Assert.False(await HasAvailabilityTableAsync(removal));
            Assert.True(_before == await ReadStateAsync(removal));
        }

        // Act
        await using (var downgrading = Environment.CreateDbContext())
            await downgrading.GetService<IMigrator>().MigrateAsync(PreviousFrontier);

        // Assert
        await using (var previous = Environment.CreateDbContext())
        {
            Assert.Equal(12, (await previous.Database.GetAppliedMigrationsAsync()).Count());
            Assert.True(await HasAvailabilityTableAsync(previous));
            Assert.True(_before == await ReadStateAsync(previous));
            var migration = previous.GetService<IMigrationsAssembly>();
            var model = migration.CreateMigration(migration.Migrations[PreviousFrontier],
                previous.Database.ProviderName!).TargetModel;
            var options = new DbContextOptionsBuilder().UseNpgsql(previous.Database.GetConnectionString())
                .UseModel(model).Options;
            await using var historical = new DbContext(options);
            var row = Assert.Single(await historical.Set<Dictionary<string, object>>(
                "Unrolld.Data.Entities.AdminAvailability").AsNoTracking().ToListAsync());
            Assert.Equal(1, row["Id"]);
            Assert.Equal(Guid.Empty, row["Revision"]);
        }

        // Act
        await using (var reupgrading = Environment.CreateDbContext())
        {
            await reupgrading.GetService<IMigrator>().MigrateAsync("20261221195039_RemoveAdminAvailability");
            Assert.Equal(13, (await reupgrading.Database.GetAppliedMigrationsAsync()).Count());
            Assert.False(await HasAvailabilityTableAsync(reupgrading));
            Assert.True(_before == await ReadStateAsync(reupgrading));
            await reupgrading.Database.MigrateAsync();
        }

        // Assert
        await using var final = Environment.CreateDbContext();
        Assert.Equal(16, (await final.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Empty(await final.Database.GetPendingMigrationsAsync());
        Assert.False(await HasAvailabilityTableAsync(final));
        Assert.False(final.Database.HasPendingModelChanges());
        Assert.True(_before == await ReadStateAsync(final));
    }

    private static async Task<bool> HasAvailabilityTableAsync(AppDbContext db)
    {
        await db.Database.OpenConnectionAsync();
        var tables = await db.Database.GetDbConnection().GetSchemaAsync("Tables");
        return tables.Rows.Cast<DataRow>().Any(row => row["table_name"].ToString() == "AdminAvailability");
    }

    private static async Task<string> ReadStateAsync(AppDbContext db) => JsonSerializer.Serialize(new
    {
        Users = await db.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
        Roles = await db.UserRoles.AsNoTracking().OrderBy(x => x.UserId).ThenBy(x => x.RoleId).ToListAsync(),
        Tokens = await db.RefreshTokens.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
        History = await db.UserBans.AsNoTracking().OrderBy(x => x.Id).ToListAsync()
    });
}
