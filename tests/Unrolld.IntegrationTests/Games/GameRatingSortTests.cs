using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Games;

public sealed class GameRatingSortTests : IntegrationTestBase
{
    private readonly Dictionary<int, Game> games = [];
    [Theory]
    [InlineData("ratingcount", "", "4,5,1,3,2")]
    [InlineData("RatingCount", "Desc", "2,1,3,4,5")]
    [InlineData("AVERAGERATING", "Asc", "1,2,3,4,5")]
    [InlineData("AverageRating", "Desc", "3,1,2,4,5")]
    public async Task Query_OnRatingSort_OrdersFilteredGamesBeforePaging(string field, string direction, string order)
    {
        await SeedGamesAsync();
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var directionQuery = direction.Length == 0 ? "" : $"&SortDirection={direction}";
        var query = $"/api/games?Name=Match&SortBy={field}{directionQuery}&PageSize=1";
        string[] expectedOrder = order.Split(',');
        decimal?[] averages = [4.3m, 4.3m, 5m, null, null];
        long[] counts = [3, 4, 3, 0, 0];

        for (int number = 1; number <= expectedOrder.Length; number++)
        {
            var page = await reader.GetFromJsonAsync<PagedResponse<JsonElement>>($"{query}&Page={number}");
            Assert.NotNull(page);
            Assert.Equal(5, page.TotalCount);
            var item = Assert.Single(page.Items);
            int expectedId = expectedOrder[number - 1][0] - '0';
            Assert.Equal(GameId(expectedId), item.GetProperty("id").GetInt64());
            var summary = item.GetProperty("ratingSummary");
            Assert.Equal(counts[expectedId - 1], summary.GetProperty("ratingCount").GetInt64());
            var average = summary.GetProperty("averageRating");
            if (averages[expectedId - 1] is decimal value)
                Assert.Equal(value, average.GetDecimal());
            else
                Assert.Equal(JsonValueKind.Null, average.ValueKind);
        }
    }

    [Theory]
    [InlineData("All", "RatingCount")]
    [InlineData("Deleted", "RatingCount")]
    [InlineData("All", "AverageRating")]
    [InlineData("Deleted", "AverageRating")]
    [InlineData("All", "FavoriteCount")]
    [InlineData("Deleted", "FavoriteCount")]
    [InlineData("All", "WishlistCount")]
    [InlineData("Deleted", "WishlistCount")]
    public async Task Query_OnAggregateSortInRecoveryState_RejectsTheSortWithoutGrantingAccess(string state, string field)
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        string path = $"/api/games?State={state}&SortBy={field}";

        using var invalid = await staff.GetAsync(path);
        using var forbidden = await reader.GetAsync(path);

        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(forbidden, HttpStatusCode.Forbidden);
    }

    private long GameId(int number) => games[number].Id;

    private async Task SeedGamesAsync()
    {
        var authors = new long[4];
        for (int index = 0; index < authors.Length; index++)
            authors[index] = (await Environment.CreateActorAsync("User")).Id;

        await using var db = Environment.CreateDbContext();
        AddGame(1, "Match fifth", [4, 4, 5]);
        AddGame(2, "Match first", [4, 4, 4, 5]);
        AddGame(3, "Match third", [5, 5, 5]);
        AddGame(4, "Match fourth", []);
        AddGame(5, "Match second", []);
        AddGame(6, "Match deleted", [5], DateTime.UnixEpoch);
        AddGame(7, "Unrelated", [5]);
        await db.SaveChangesAsync();

        void AddGame(int number, string name, int[] ratings, DateTime? deletedAt = null)
        {
            var game = new Game { Name = name, CreatedAt = DateTime.UnixEpoch, DeletedAt = deletedAt };
            games.Add(number, game);
            db.Games.Add(game);
            for (int index = 0; index < ratings.Length; index++)
            {
                db.Reviews.Add(new Review
                {
                    Game = game,
                    AuthorId = authors[index],
                    Rating = ratings[index],
                    Text = "Review",
                    CreatedAt = DateTime.UnixEpoch,
                });
            }
        }
    }
}
