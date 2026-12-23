using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class GameSystemRatingSortTests : IntegrationTestBase
{
    [Theory]
    [InlineData("ratingcount", "", "4,5,1,3,2")]
    [InlineData("RatingCount", "Desc", "2,1,3,4,5")]
    [InlineData("AVERAGERATING", "Asc", "1,2,3,4,5")]
    [InlineData("AverageRating", "Desc", "3,1,2,4,5")]
    public async Task Query_OnRatingSort_OrdersFilteredSystemsBeforePaging(string field, string direction, string order)
    {
        await SeedSystemsAsync();
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var directionQuery = direction.Length == 0 ? "" : $"&SortDirection={direction}";
        var query = $"/api/game-systems?Name=Match&SortBy={field}{directionQuery}&PageSize=1";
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
            Assert.Equal(SystemId(expectedId), item.GetProperty("id").GetGuid());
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
    public async Task Query_OnRatingSortInRecoveryState_RejectsTheSortWithoutGrantingAccess(string state, string field)
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        string path = $"/api/game-systems?State={state}&SortBy={field}";

        using var invalid = await staff.GetAsync(path);
        using var forbidden = await reader.GetAsync(path);

        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(forbidden, HttpStatusCode.Forbidden);
    }

    private static Guid SystemId(int number) => new(number, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    private async Task SeedSystemsAsync()
    {
        var authors = new string[4];
        for (int index = 0; index < authors.Length; index++)
            authors[index] = (await Environment.CreateActorAsync("User")).Id;

        await using var db = Environment.CreateDbContext();
        AddSystem(1, "Match fifth", [4, 4, 5]);
        AddSystem(2, "Match first", [4, 4, 4, 5]);
        AddSystem(3, "Match third", [5, 5, 5]);
        AddSystem(4, "Match fourth", []);
        AddSystem(5, "Match second", []);
        AddSystem(6, "Match deleted", [5], DateTime.UnixEpoch);
        AddSystem(7, "Unrelated", [5]);
        await db.SaveChangesAsync();

        void AddSystem(int number, string name, int[] ratings, DateTime? deletedAt = null)
        {
            Guid id = SystemId(number);
            db.GameSystems.Add(new GameSystem { Id = id, Name = name, CreatedAt = DateTime.UnixEpoch, DeletedAt = deletedAt });
            for (int index = 0; index < ratings.Length; index++)
            {
                db.GameSystemReviews.Add(new GameSystemReview
                {
                    Id = Guid.NewGuid(),
                    GameSystemId = id,
                    AuthorId = authors[index],
                    Rating = ratings[index],
                    Text = "Review",
                    CreatedAt = DateTime.UnixEpoch,
                });
            }
        }
    }
}
