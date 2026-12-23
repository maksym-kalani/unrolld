using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystemReview;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class GameSystemRatingLiveTests : IntegrationTestBase
{
    [Fact]
    public async Task Query_OnReviewLifecycle_ReordersBothRatingSortsWithoutWaiting()
    {
        var actor = await Environment.CreateActorAsync("User");
        using var author = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        await SeedThresholdPairAsync(actor.Id);
        string reviews = $"/api/game-systems/{SystemId(1)}/reviews";
        await AssertRankingAsync(reader, "AverageRating", [2, 1]);
        await AssertRankingAsync(reader, "RatingCount", [2, 1]);

        using var posted = await author.PostAsJsonAsync(reviews, new CreateGameSystemReviewRequest { Rating = 5, Text = "Posted" });
        Assert.Equal(HttpStatusCode.Created, posted.StatusCode);
        var review = await posted.Content.ReadFromJsonAsync<GameSystemReviewResponse>();
        Assert.NotNull(review);
        await AssertRankingAsync(reader, "AverageRating", [1, 2]);
        await AssertRankingAsync(reader, "RatingCount", [1, 2]);

        using var edited = await author.PutAsJsonAsync($"{reviews}/{review.Id}", new UpdateGameSystemReviewRequest { Rating = 1, Text = "Edited" });
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        await AssertRankingAsync(reader, "AverageRating", [2, 1]);
        await AssertRankingAsync(reader, "RatingCount", [1, 2]);

        using var deleted = await author.DeleteAsync($"{reviews}/{review.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await AssertRankingAsync(reader, "AverageRating", [2, 1]);
        await AssertRankingAsync(reader, "RatingCount", [2, 1]);
    }

    [Fact]
    public async Task Query_OnLargeAverageSortedPage_PreservesTotalsAndDoesNotRepeatItems()
    {
        var author = await Environment.CreateActorAsync("User");
        await using (var db = Environment.CreateDbContext())
        {
            for (int index = 1; index <= 101; index++)
                db.GameSystems.Add(NewSystem(index));
            db.GameSystemReviews.Add(NewReview(101, author.Id));
            await db.SaveChangesAsync();
        }

        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        const string query = "/api/game-systems?SortBy=AverageRating&SortDirection=Asc&PageSize=100";
        var first = Assert.IsType<PagedResponse<JsonElement>>(await reader.GetFromJsonAsync<PagedResponse<JsonElement>>(query));
        var last = Assert.IsType<PagedResponse<JsonElement>>(await reader.GetFromJsonAsync<PagedResponse<JsonElement>>($"{query}&Page=2"));
        var beyond = Assert.IsType<PagedResponse<JsonElement>>(await reader.GetFromJsonAsync<PagedResponse<JsonElement>>($"{query}&Page=3"));

        Assert.Equal(101, first.TotalCount);
        Assert.True(first.HasNextPage);
        Assert.Equal(101, last.TotalCount);
        Assert.False(last.HasNextPage);
        Assert.Equal(101, beyond.TotalCount);
        Assert.Empty(beyond.Items);
        Assert.Equal(new[] { SystemId(101) }.Concat(Enumerable.Range(1, 100).Select(SystemId)),
            first.Items.Concat(last.Items).Select(item => item.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task Query_OnApiRestart_UsesExistingDatabaseRatingsWithoutRebuild()
    {
        var actor = await Environment.CreateActorAsync("User");
        await SeedThresholdPairAsync(actor.Id);
        await Environment.RestartAsync();
        using var reader = Environment.CreateBearerClient(await Environment.LoginAsync(actor));

        await AssertRankingAsync(reader, "AverageRating", [2, 1]);
        var detail = await reader.GetFromJsonAsync<JsonElement>($"/api/game-systems/{SystemId(2)}");
        var summary = detail.GetProperty("ratingSummary");
        Assert.Equal(1L, summary.GetProperty("ratingCount").GetInt64());
        Assert.Equal(3m, summary.GetProperty("averageRating").GetDecimal());
    }

    [Fact]
    public async Task Query_OnFilteredOutRatingSort_ReturnsEmptyPageWithZeroTotal()
    {
        var actor = await Environment.CreateActorAsync("User");
        await SeedThresholdPairAsync(actor.Id);
        using var reader = Environment.CreateBearerClient(await Environment.LoginAsync(actor));

        var response = await reader.GetFromJsonAsync<PagedResponse<JsonElement>>(
            "/api/game-systems?Name=missing-name&SortBy=RatingCount&SortDirection=Desc&Page=2");

        Assert.NotNull(response);
        Assert.Equal(0, response.TotalCount);
        Assert.Equal(0, response.TotalPages);
        Assert.Empty(response.Items);
        Assert.False(response.HasNextPage);
        Assert.True(response.HasPreviousPage);
    }

    private static Guid SystemId(int number) => new(number, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    private static GameSystem NewSystem(int number) => new()
    {
        Id = SystemId(number),
        Name = $"Rating system {number}",
        CreatedAt = DateTime.UnixEpoch,
    };

    private static GameSystemReview NewReview(int number, string authorId) => new()
    {
        Id = Guid.NewGuid(),
        GameSystemId = SystemId(number),
        AuthorId = authorId,
        Rating = 3,
        Text = "Stored review",
        CreatedAt = DateTime.UnixEpoch,
    };

    private static async Task AssertRankingAsync(HttpClient client, string sortBy, int[] order)
    {
        var page = await client.GetFromJsonAsync<PagedResponse<JsonElement>>($"/api/game-systems?SortBy={sortBy}&SortDirection=Desc");
        Assert.NotNull(page);
        Assert.Equal(order.Select(SystemId), page.Items.Select(item => item.GetProperty("id").GetGuid()));
    }

    private async Task SeedThresholdPairAsync(string authorId)
    {
        await using var db = Environment.CreateDbContext();
        db.GameSystems.AddRange(NewSystem(1), NewSystem(2));
        db.GameSystemReviews.Add(NewReview(2, authorId));
        await db.SaveChangesAsync();
    }
}
