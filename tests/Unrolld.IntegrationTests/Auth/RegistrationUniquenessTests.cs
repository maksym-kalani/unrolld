using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class RegistrationUniquenessTests : IntegrationTestBase
{
    [Theory]
    [InlineData("email", "EmailIndex")]
    [InlineData("username", "UserNameIndex")]
    public async Task Save_OnDuplicateNormalizedIdentity_RejectsAtDatabaseBoundary(string duplicate, string index)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var request = AccountAccessTests.Registration();
        var user = new User
        {
            UserName = duplicate == "username" ? actor.UserName.ToUpperInvariant() : request.UserName,
            Email = duplicate == "email" ? actor.Email.ToUpperInvariant() : request.Email,
            CreatedAt = DateTime.UtcNow
        };
        await Environment.WithIdentityAsync(manager =>
        {
            user.NormalizedUserName = manager.NormalizeName(user.UserName);
            user.NormalizedEmail = manager.NormalizeEmail(user.Email);
            return Task.CompletedTask;
        });
        await using var write = Environment.CreateDbContext();
        write.Users.Add(user);

        // Act
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync());

        // Assert
        var provider = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, provider.SqlState);
        Assert.Equal(index, provider.ConstraintName);
        await using var committed = Environment.CreateDbContext();
        var retained = Assert.Single(await committed.Users.AsNoTracking().ToListAsync());
        Assert.Equal(actor.Id, retained.Id);
        Assert.Equal(actor.Email, retained.Email);
        Assert.Equal(actor.UserName, retained.UserName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Migrate_OnCleanOrDuplicateNormalizedEmails_PreservesDataAndHistory(bool duplicates)
    {
        // Arrange
        var postgres = PostgresRun.Current;
        string database = $"email_upgrade_{Guid.NewGuid():N}";
        await postgres.CreateDatabaseAsync(database, empty: true);
        try
        {
            string connection = postgres.ConnectionString(database);
            string[] history;
            string[] pending;
            string accounts;
            await using (var arrange = PostgresRun.CreateDbContext(connection))
            {
                await arrange.GetService<IMigrator>().MigrateAsync("20261229220643_AddYearlyRecaps");
                arrange.Users.AddRange(new User
                {
                    UserName = "upgrade_left",
                    NormalizedUserName = "UPGRADE_LEFT",
                    Email = "upgrade@example.test",
                    NormalizedEmail = "UPGRADE@EXAMPLE.TEST",
                    PasswordHash = "synthetic-left-hash",
                    CreatedAt = DateTime.UtcNow
                }, new User
                {
                    UserName = "upgrade_right",
                    NormalizedUserName = "UPGRADE_RIGHT",
                    Email = duplicates ? "UPGRADE@example.test" : "other@example.test",
                    NormalizedEmail = duplicates ? "UPGRADE@EXAMPLE.TEST" : "OTHER@EXAMPLE.TEST",
                    PasswordHash = "synthetic-right-hash",
                    CreatedAt = DateTime.UtcNow
                });
                await arrange.SaveChangesAsync();
                history = (await arrange.Database.GetAppliedMigrationsAsync()).ToArray();
                pending = (await arrange.Database.GetPendingMigrationsAsync()).ToArray();
                Assert.NotEmpty(pending);
                accounts = JsonSerializer.Serialize(await arrange.Users.AsNoTracking().OrderBy(user => user.Id).ToArrayAsync());
            }

            // Act
            await using (var migrate = PostgresRun.CreateDbContext(connection))
            {
                if (duplicates)
                {
                    var error = await Assert.ThrowsAsync<PostgresException>(() => migrate.Database.MigrateAsync());
                    Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
                    Assert.Equal("EmailIndex", error.ConstraintName);
                }
                else
                {
                    await migrate.Database.MigrateAsync();
                }
            }

            // Assert
            await using var committed = PostgresRun.CreateDbContext(connection);
            Assert.Equal(accounts, JsonSerializer.Serialize(await committed.Users.AsNoTracking().OrderBy(user => user.Id).ToArrayAsync()));
            Assert.Equal(duplicates ? history : history.Concat(pending).ToArray(), await committed.Database.GetAppliedMigrationsAsync());
            Assert.Equal(duplicates ? pending : [], await committed.Database.GetPendingMigrationsAsync());
            if (!duplicates)
            {
                foreach (string field in new[] { "email", "username" })
                {
                    await using var write = PostgresRun.CreateDbContext(connection);
                    write.Users.Add(new User
                    {
                        UserName = field == "username" ? "UPGRADE_LEFT" : "upgrade_third",
                        NormalizedUserName = field == "username" ? "UPGRADE_LEFT" : "UPGRADE_THIRD",
                        Email = field == "email" ? "UPGRADE@example.test" : "third@example.test",
                        NormalizedEmail = field == "email" ? "UPGRADE@EXAMPLE.TEST" : "THIRD@EXAMPLE.TEST",
                        CreatedAt = DateTime.UtcNow
                    });
                    var error = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync());
                    var provider = Assert.IsType<PostgresException>(error.InnerException);
                    Assert.Equal(PostgresErrorCodes.UniqueViolation, provider.SqlState);
                    Assert.Equal(field == "email" ? "EmailIndex" : "UserNameIndex", provider.ConstraintName);
                }
            }
        }
        finally
        {
            await postgres.DropDatabaseAsync(database);
        }
    }
}
