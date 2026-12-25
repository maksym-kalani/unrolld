using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Review;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class ReviewRenameMigrationTests : IntegrationTestBase
{
    private readonly Guid _systemId = Guid.NewGuid();
    private readonly Guid _reviewId = Guid.NewGuid();
    private string _authorId = default!;
    private const string PreviousMigration = "20261224174810_AddUserFavoriteGameSystems";

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            var author = await db.Users.AsNoTracking().SingleAsync();
            _authorId = author.Id;
            await using (var priorCatalog = new PriorGameCatalogContext(
                new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(db.Database.GetDbConnection()).Options))
            {
                priorCatalog.Games.Add(new Game { Id = _systemId, Name = "Review rename", CreatedAt = DateTime.UnixEpoch });
                await priorCatalog.SaveChangesAsync();
            }
            await using var oldModel = new PriorReviewContext(
                new DbContextOptionsBuilder<PriorReviewContext>().UseNpgsql(db.Database.GetDbConnection()).Options);
            oldModel.Reviews.Add(new Review
            {
                Id = _reviewId,
                GameId = _systemId,
                AuthorId = author.Id,
                Rating = 4,
                Text = "Preserved review",
                CreatedAt = DateTime.UnixEpoch,
            });
            await oldModel.SaveChangesAsync();
        };
    }

    [Fact]
    public async Task UpgradeAndDowngrade_OnExistingReview_RenamesObjectsAndPreservesData()
    {
        // Arrange
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        using var response = await reader.GetAsync($"/api/reviews?gameId={_systemId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResponse<ReviewResponse>>();
        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
        var review = Assert.Single(page.Items);
        Assert.Equal((_reviewId, _authorId, "Preserved review", 4, DateTime.UnixEpoch),
            (review.Id, review.AuthorId, review.Text, review.Rating, review.CreatedAt));
        await using (var db = Environment.CreateDbContext())
        {
            var names = await ReadObjectNamesAsync(db, "Reviews");
            Assert.Contains("PK_Reviews", names);
            Assert.Contains("FK_Reviews_AspNetUsers_AuthorId", names);
            Assert.Contains("FK_Reviews_Games_GameId", names);
            Assert.Contains("IX_Reviews_AuthorId", names);
            Assert.Contains("IX_Reviews_GameId_AuthorId", names);
            Assert.DoesNotContain("GameSystemReviews", names);
            db.Reviews.Add(new Review
            {
                Id = Guid.NewGuid(),
                GameId = _systemId,
                AuthorId = _authorId,
                Rating = 2,
                Text = "Duplicate",
                CreatedAt = DateTime.UnixEpoch,
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        await using (var downgrade = Environment.CreateDbContext())
            await downgrade.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        await using (var prior = new PriorReviewContext(
            new DbContextOptionsBuilder<PriorReviewContext>().UseNpgsql(Environment.Settings["ConnectionStrings:DefaultConnection"]).Options))
        {
            var retained = await prior.Reviews.AsNoTracking().SingleAsync();
            Assert.Equal((_reviewId, _authorId, _systemId, "Preserved review", 4),
                (retained.Id, retained.AuthorId, retained.GameId, retained.Text, retained.Rating));
            var names = await ReadObjectNamesAsync(prior, "GameSystemReviews");
            Assert.Contains("PK_GameSystemReviews", names);
            Assert.Contains("FK_GameSystemReviews_AspNetUsers_AuthorId", names);
            Assert.Contains("FK_GameSystemReviews_GameSystems_GameSystemId", names);
            Assert.Contains("IX_GameSystemReviews_AuthorId", names);
            Assert.Contains("IX_GameSystemReviews_GameSystemId_AuthorId", names);
            Assert.DoesNotContain("Reviews", names);
        }
        await using (var upgrade = Environment.CreateDbContext())
            await upgrade.GetService<IMigrator>().MigrateAsync();
        await using var final = Environment.CreateDbContext();
        var finalReview = await final.Reviews.AsNoTracking().SingleAsync();
        Assert.Equal((_reviewId, _authorId, _systemId, "Preserved review", 4),
            (finalReview.Id, finalReview.AuthorId, finalReview.GameId, finalReview.Text, finalReview.Rating));
    }

    private static async Task<HashSet<string>> ReadObjectNamesAsync(DbContext context, string tableName)
    {
        await context.Database.OpenConnectionAsync();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT conname FROM pg_constraint WHERE conrelid = to_regclass(@table) UNION SELECT indexname FROM pg_indexes WHERE schemaname = 'public' AND tablename = @tableName";
        var table = $"public.\"{tableName}\"";
        var tableParameter = command.CreateParameter();
        tableParameter.ParameterName = "table";
        tableParameter.Value = table;
        command.Parameters.Add(tableParameter);
        var nameParameter = command.CreateParameter();
        nameParameter.ParameterName = "tableName";
        nameParameter.Value = tableName;
        command.Parameters.Add(nameParameter);
        var names = new HashSet<string>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            names.Add(reader.GetString(0));
        return names;
    }
}
