using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class RegistrationMigrationTests : IntegrationTestBase
{
    private const string PriorMigration = "20261205220943_AccountWriteCoordination";

    [Theory]
    [InlineData("duplicate@example.test", "DUPLICATE@EXAMPLE.TEST")]
    [InlineData("cafe\u0301@example.test", "CAFÉ@EXAMPLE.TEST")]
    public async Task Migrate_OnDuplicateNormalizedEmail_PreservesDataIndexesAndHistoryUntilRepair(
        string firstEmail, string secondEmail)
    {
        // Arrange
        await using (var prior = Environment.CreateDbContext())
            await prior.GetService<IMigrator>().MigrateAsync(PriorMigration);
        var first = await Environment.CreateActorAsync("User");
        var second = await Environment.CreateActorAsync("User");
        await Environment.WithIdentityAsync(async manager =>
        {
            bool requireUniqueEmail = manager.Options.User.RequireUniqueEmail;
            manager.Options.User.RequireUniqueEmail = false;
            try
            {
                var left = await manager.FindByIdAsync(first.Id);
                var right = await manager.FindByIdAsync(second.Id);
                Assert.NotNull(left);
                Assert.NotNull(right);
                Assert.True((await manager.SetEmailAsync(left, firstEmail)).Succeeded);
                Assert.True((await manager.SetEmailAsync(right, secondEmail)).Succeeded);
                Assert.Equal(manager.NormalizeEmail(firstEmail), manager.NormalizeEmail(secondEmail));
            }
            finally
            {
                manager.Options.User.RequireUniqueEmail = requireUniqueEmail;
            }
        });
        await using var baseline = Environment.CreateDbContext();
        string users = JsonSerializer.Serialize(await baseline.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync());
        string memberships = JsonSerializer.Serialize(await baseline.UserRoles.AsNoTracking().OrderBy(x => x.UserId).ThenBy(x => x.RoleId).ToListAsync());
        var history = (await baseline.Database.GetAppliedMigrationsAsync()).ToArray();
        var indexes = await PostgresIndexSnapshot.ReadAsync(baseline);
        Assert.Equal(PriorMigration, history[^1]);
        Assert.Contains(indexes, index => index.Contains("EmailIndex", StringComparison.Ordinal) &&
            !index.Contains("UNIQUE", StringComparison.Ordinal));

        // Act
        for (int attempt = 0; attempt < 2; attempt++)
        {
            await using var migration = Environment.CreateDbContext();
            var failure = await Assert.ThrowsAsync<PostgresException>(() => migration.Database.MigrateAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, failure.SqlState);

            // Assert
            await using var unchanged = Environment.CreateDbContext();
            Assert.Equal(history, await unchanged.Database.GetAppliedMigrationsAsync());
            Assert.Equal(indexes, await PostgresIndexSnapshot.ReadAsync(unchanged));
            Assert.True(users == JsonSerializer.Serialize(await unchanged.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync()));
            Assert.True(memberships == JsonSerializer.Serialize(await unchanged.UserRoles.AsNoTracking().OrderBy(x => x.UserId).ThenBy(x => x.RoleId).ToListAsync()));
            Assert.Empty(await unchanged.RefreshTokens.AsNoTracking().ToListAsync());
        }

        // Arrange
        await Environment.WithIdentityAsync(async manager =>
        {
            var repaired = await manager.FindByIdAsync(second.Id);
            Assert.NotNull(repaired);
            Assert.True((await manager.SetEmailAsync(repaired, "reviewed-synthetic-repair@example.test")).Succeeded);
        });

        // Act
        await Environment.RestartAsync();
        await Environment.RestartAsync();

        // Assert
        await using var upgraded = Environment.CreateDbContext();
        Assert.Equal(history.Length + 1, (await upgraded.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Empty(await upgraded.Database.GetPendingMigrationsAsync());
        Assert.Equal(3, await upgraded.Users.CountAsync());
        Assert.Equal(3, await upgraded.UserRoles.CountAsync());
        Assert.Equal(firstEmail, (await upgraded.Users.AsNoTracking().SingleAsync(x => x.Id == first.Id)).Email);
        Assert.Contains(await PostgresIndexSnapshot.ReadAsync(upgraded), index =>
            index.Contains("EmailIndex", StringComparison.Ordinal) && index.Contains("UNIQUE", StringComparison.Ordinal));
        using var client = Environment.CreateClient();
        var request = AccountAccessTests.Registration();
        request.Email = secondEmail;
        using var duplicate = await client.PostAsJsonAsync("/api/auth/register", request);
        await HttpAssert.ProblemAsync(duplicate, HttpStatusCode.Conflict);
        Assert.Contains("Email is already in use.", await duplicate.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Migrate_OnNullsAndNormalizationDrift_PreservesStoredValuesAndUsesNormalizedIndex()
    {
        // Arrange
        await using (var prior = Environment.CreateDbContext())
            await prior.GetService<IMigrator>().MigrateAsync(PriorMigration);
        await using (var seed = Environment.CreateDbContext())
        {
            seed.Users.AddRange(
                new AppUser { UserName = "null_one", NormalizedUserName = "NULL_ONE" },
                new AppUser { UserName = "null_two", NormalizedUserName = "NULL_TWO" },
                new AppUser { UserName = "drift_one", NormalizedUserName = "DRIFT_ONE", Email = "same@example.test", NormalizedEmail = "legacy-one" },
                new AppUser { UserName = "drift_two", NormalizedUserName = "DRIFT_TWO", Email = "same@example.test", NormalizedEmail = "legacy-two" });
            await seed.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        string users = JsonSerializer.Serialize(await baseline.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync());

        // Act
        await Environment.RestartAsync();
        await Environment.RestartAsync();

        // Assert
        await using var db = Environment.CreateDbContext();
        Assert.True(users == JsonSerializer.Serialize(await db.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync()));
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        db.Users.Add(new AppUser { UserName = "null_three", NormalizedUserName = "NULL_THREE" });
        await db.SaveChangesAsync();
        Assert.Equal(3, await db.Users.CountAsync(x => x.NormalizedEmail == null));
        db.Users.Add(new AppUser
        {
            UserName = "normalized_duplicate",
            NormalizedUserName = "NORMALIZED_DUPLICATE",
            Email = "different@example.test",
            NormalizedEmail = "legacy-one"
        });
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var provider = Assert.IsType<PostgresException>(failure.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, provider.SqlState);
        Assert.Equal("EmailIndex", provider.ConstraintName);
        await using var persisted = Environment.CreateDbContext();
        Assert.Equal(6, await persisted.Users.CountAsync());
        Assert.False(await persisted.Users.AnyAsync(x => x.UserName == "normalized_duplicate"));
    }
}
