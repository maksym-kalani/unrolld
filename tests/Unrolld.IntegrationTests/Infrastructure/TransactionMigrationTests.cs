using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class TransactionMigrationTests : IntegrationTestBase
{
    private const string PreviousFrontier = "20261221215322_AddGameSystemReviews";
    private string _before = "";

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousFrontier);
            Assert.True(await HasRevisionColumnAsync(db));
            var user = await db.Users.SingleAsync();
            var system = new GameSystem { Id = Guid.NewGuid(), Name = "Retained catalog", CreatedAt = DateTime.UnixEpoch };
            db.GameSystems.Add(system);
            db.GameSystemReviews.Add(new GameSystemReview
            {
                Id = Guid.NewGuid(),
                GameSystemId = system.Id,
                AuthorId = user.Id,
                Rating = 5,
                Text = "Retained review",
                CreatedAt = DateTime.UnixEpoch
            });
            db.RefreshTokens.Add(new RefreshToken
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Token = new string('a', 64),
                CreatedAt = DateTime.UnixEpoch,
                ExpiresAt = DateTime.UtcNow.AddDays(1)
            });
            db.UserBans.AddRange(
                new UserBan
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    BannedByUserId = user.Id,
                    UnbannedByUserId = user.Id,
                    BannedAt = DateTime.UnixEpoch,
                    UnbannedAt = DateTime.UnixEpoch.AddDays(1),
                    Reason = "Retained IDs"
                },
                new UserBan { Id = Guid.NewGuid(), UserId = null, BannedAt = DateTime.UnixEpoch, Reason = "Legacy absent participant" });
            await db.SaveChangesAsync();
            _before = await ReadStateAsync(db);
        };
    }

    [Fact]
    public async Task Migrate_OnRevisionRemoval_UpDownAndUpPreserveAccountsCredentialsResourcesAndParticipantIds()
    {
        // Arrange
        await using (var upgraded = Environment.CreateDbContext())
        {
            Assert.False(await HasRevisionColumnAsync(upgraded));
            Assert.True(_before == await ReadStateAsync(upgraded));
            Assert.False(upgraded.Database.HasPendingModelChanges());
        }

        // Act
        await using (var downgrade = Environment.CreateDbContext())
            await downgrade.GetService<IMigrator>().MigrateAsync(PreviousFrontier);

        // Assert
        await using (var previous = Environment.CreateDbContext())
        {
            Assert.True(await HasRevisionColumnAsync(previous));
            Assert.True(_before == await ReadStateAsync(previous));
            Assert.Equal("20261221230254_RemoveAccountWriteRevision", Assert.Single(await previous.Database.GetPendingMigrationsAsync()));
        }

        // Act
        await using (var upgrade = Environment.CreateDbContext())
            await upgrade.Database.MigrateAsync();

        // Assert
        await using var final = Environment.CreateDbContext();
        Assert.False(await HasRevisionColumnAsync(final));
        Assert.True(_before == await ReadStateAsync(final));
        Assert.Empty(await final.Database.GetPendingMigrationsAsync());
        Assert.False(final.Database.HasPendingModelChanges());
    }

    private static async Task<bool> HasRevisionColumnAsync(AppDbContext db)
    {
        await db.Database.OpenConnectionAsync();
        var columns = await db.Database.GetDbConnection().GetSchemaAsync("Columns");
        return columns.Rows.Cast<DataRow>().Any(row => row["table_name"].ToString() == "AspNetUsers"
            && row["column_name"].ToString() == "WriteRevision");
    }

    private static async Task<string> ReadStateAsync(AppDbContext db) => JsonSerializer.Serialize(new
    {
        Users = await db.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
        Roles = await db.UserRoles.AsNoTracking().OrderBy(x => x.UserId).ThenBy(x => x.RoleId).ToListAsync(),
        Tokens = await db.RefreshTokens.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
        Bans = await db.UserBans.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
        Systems = await db.GameSystems.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
        Reviews = await db.GameSystemReviews.AsNoTracking().OrderBy(x => x.Id).ToListAsync()
    });
}
