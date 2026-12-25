using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class GameRenameMigrationTests : IntegrationTestBase
{
    private const string PreviousMigration = "20261225145500_RenameGameSystemReviewsToReviews";
    private readonly Guid _gameId = Guid.NewGuid();
    private string _authorId = default!;

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            _authorId = await db.Users.Select(user => user.Id).SingleAsync();
            await using var prior = new PriorGameCatalogContext(
                new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(db.Database.GetDbConnection()).Options);
            prior.Games.Add(new Game { Id = _gameId, Name = "Preserved game", CreatedAt = DateTime.UnixEpoch });
            prior.GameLinks.Add(new GameLink { Id = Guid.NewGuid(), GameId = _gameId, Name = "Source", Url = "https://example.test" });
            prior.GameTags.Add(new GameTag { Id = Guid.NewGuid(), GameId = _gameId, Value = "tag" });
            prior.UserFavoriteGames.Add(new UserFavoriteGame { GameId = _gameId, UserId = _authorId, AddedAt = DateTime.UnixEpoch });
            prior.Reviews.Add(new Review
            {
                Id = Guid.NewGuid(),
                GameId = _gameId,
                AuthorId = _authorId,
                Rating = 4,
                Text = "Review",
                CreatedAt = DateTime.UnixEpoch,
            });
            prior.StoredFiles.Add(new StoredFile
            {
                Id = Guid.NewGuid(),
                GameId = _gameId,
                UploaderId = _authorId,
                BlobKey = Guid.NewGuid(),
                Kind = StoredFileKind.Attachment,
                FileName = "rules.pdf",
                MediaType = "application/pdf",
                Size = 42,
                CreatedAt = DateTime.UnixEpoch,
            });
            await prior.SaveChangesAsync();
        };
    }

    [Fact]
    public async Task UpgradeAndDowngrade_OnPopulatedCatalog_PreservesRowsAndRelationships()
    {
        // Arrange
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        using var response = await reader.GetAsync($"/api/games/{_gameId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using (var db = Environment.CreateDbContext())
        {
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            await AssertCatalogAsync(db);
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }
        await using var source = Environment.CreateDbContext();
        await using var prior = new PriorGameCatalogContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(source.Database.GetDbConnection()).Options);
        await AssertCatalogAsync(prior);
    }

    private async Task AssertCatalogAsync(AppDbContext db)
    {
        var game = await db.Games.AsNoTracking().Include(item => item.Links).Include(item => item.Tags).SingleAsync();
        Assert.Equal((_gameId, "Preserved game", DateTime.UnixEpoch), (game.Id, game.Name, game.CreatedAt));
        var link = Assert.Single(game.Links);
        Assert.Equal((_gameId, "Source"), (link.GameId, link.Name));
        var tag = Assert.Single(game.Tags);
        Assert.Equal((_gameId, "tag"), (tag.GameId, tag.Value));
        var favorite = await db.UserFavoriteGames.AsNoTracking().SingleAsync();
        Assert.Equal((_gameId, _authorId), (favorite.GameId, favorite.UserId));
        var review = await db.Reviews.AsNoTracking().SingleAsync();
        Assert.Equal((_gameId, _authorId, "Review"), (review.GameId, review.AuthorId, review.Text));
        var file = await db.StoredFiles.AsNoTracking().SingleAsync();
        Assert.Equal(((Guid?)_gameId, _authorId, "rules.pdf"), (file.GameId, file.UploaderId, file.FileName));
    }
}
