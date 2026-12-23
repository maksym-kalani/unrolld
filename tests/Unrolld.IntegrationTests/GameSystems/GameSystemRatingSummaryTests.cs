using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.GameSystemReview;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class GameSystemRatingSummaryTests : IntegrationTestBase
{
    [Theory]
    [InlineData(4, 4.3)]
    [InlineData(5, 4.2)]
    [InlineData(3, 4.3)]
    public async Task Get_OnPagedReviews_ReturnsRoundedSummaryOfAllRatings(int count, double expected)
    {
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var system = await SeedSystemAsync("Rated", count);
        await SeedSystemAsync("Unrelated", 1);
        var firstReviewPage = await reader.GetFromJsonAsync<PagedResponse<GameSystemReviewResponse>>($"{PathFor(system.Id)}/reviews?PageSize=1");
        Assert.NotNull(firstReviewPage);
        Assert.Single(firstReviewPage.Items);
        await AssertBothSummariesAsync(reader, system.Id, (decimal)expected, count);

        var emptyReviewPage = await reader.GetFromJsonAsync<PagedResponse<GameSystemReviewResponse>>($"{PathFor(system.Id)}/reviews?PageSize=1&Page=10");
        Assert.NotNull(emptyReviewPage);
        Assert.Empty(emptyReviewPage.Items);
        await AssertBothSummariesAsync(reader, system.Id, (decimal)expected, count);
    }

    [Fact]
    public async Task Get_OnReviewWrites_UsesCurrentCommittedRatings()
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var author = await Environment.CreateAuthenticatedClientAsync("User");
        using var creation = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "Lifecycle" });
        Assert.Equal(HttpStatusCode.Created, creation.StatusCode);
        var system = await creation.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(system.TryGetProperty("ratingSummary", out _));
        Guid id = system.GetProperty("id").GetGuid();
        string reviewPath = $"{PathFor(id)}/reviews";
        await AssertBothSummariesAsync(author, id, null, 0);

        using var posted = await author.PostAsJsonAsync(reviewPath, new CreateGameSystemReviewRequest { Rating = 2, Text = "First" });
        Assert.Equal(HttpStatusCode.Created, posted.StatusCode);
        var review = await posted.Content.ReadFromJsonAsync<GameSystemReviewResponse>();
        Assert.NotNull(review);
        await AssertBothSummariesAsync(staff, id, 2m, 1);

        using var edited = await author.PutAsJsonAsync($"{reviewPath}/{review.Id}", new UpdateGameSystemReviewRequest { Rating = 5, Text = "Edited" });
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        await AssertBothSummariesAsync(staff, id, 5m, 1);

        using var renamed = await staff.PutAsJsonAsync(PathFor(id), new UpdateGameSystemRequest { Name = "Renamed" });
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.False((await renamed.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("ratingSummary", out _));

        using var duplicate = await author.PostAsJsonAsync(reviewPath, new CreateGameSystemReviewRequest { Rating = 1, Text = "Duplicate" });
        await HttpAssert.ProblemAsync(duplicate, HttpStatusCode.Conflict);
        await AssertBothSummariesAsync(staff, id, 5m, 1);

        using var removed = await staff.DeleteAsync($"{reviewPath}/{review.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await AssertBothSummariesAsync(author, id, null, 0);
    }

    [Fact]
    public async Task Get_OnDeletedAuthorOrSystem_PreservesReviewsAndHidesOnlyTheDeletedSystemSummary()
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var author = await Environment.CreateActorAsync("User");
        var system = await SeedSystemAsync("Retained", 1, author);
        var visible = await SeedSystemAsync("Visible", 0);
        await AssertBothSummariesAsync(reader, system.Id, 5m, 1);

        using var deletedAuthor = await staff.DeleteAsync($"/api/users/{author.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deletedAuthor.StatusCode);
        await AssertBothSummariesAsync(reader, system.Id, 5m, 1);

        using var deletedSystem = await staff.DeleteAsync(PathFor(system.Id));
        Assert.Equal(HttpStatusCode.NoContent, deletedSystem.StatusCode);
        using var hiddenDetail = await staff.GetAsync(PathFor(system.Id));
        await HttpAssert.ProblemAsync(hiddenDetail, HttpStatusCode.NotFound);
        var active = await GetListAsync(reader);
        Assert.Equal(visible.Id, Assert.Single(active.Items).GetProperty("id").GetGuid());
        var deleted = await GetListAsync(staff, "?State=Deleted");
        Assert.False(Assert.Single(deleted.Items).TryGetProperty("ratingSummary", out _));
        var all = await GetListAsync(staff, "?State=All");
        Assert.False(FindItem(all, system.Id).TryGetProperty("ratingSummary", out _));
        AssertSummary(FindItem(all, visible.Id), null, 0);

        using var restored = await staff.PostAsync($"{PathFor(system.Id)}/restore", null);
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        await AssertBothSummariesAsync(reader, system.Id, 5m, 1);
    }

    private static string PathFor(Guid id) => $"/api/game-systems/{id}";

    private static async Task<PagedResponse<JsonElement>> GetListAsync(HttpClient client, string query = "") =>
        Assert.IsType<PagedResponse<JsonElement>>(await client.GetFromJsonAsync<PagedResponse<JsonElement>>($"/api/game-systems{query}"));

    private static JsonElement FindItem(PagedResponse<JsonElement> page, Guid id) =>
        Assert.Single(page.Items, item => item.GetProperty("id").GetGuid() == id);

    private static async Task AssertBothSummariesAsync(HttpClient client, Guid id, decimal? average, long count)
    {
        AssertSummary(FindItem(await GetListAsync(client), id), average, count);
        AssertSummary(await client.GetFromJsonAsync<JsonElement>(PathFor(id)), average, count);
    }

    private static void AssertSummary(JsonElement item, decimal? expectedAverage, long count)
    {
        var summary = item.GetProperty("ratingSummary");
        Assert.Equal(count, summary.GetProperty("ratingCount").GetInt64());
        var average = summary.GetProperty("averageRating");
        if (expectedAverage is decimal value)
            Assert.Equal(value, average.GetDecimal());
        else
            Assert.Equal(JsonValueKind.Null, average.ValueKind);
    }

    private async Task<GameSystem> SeedSystemAsync(string name, int reviewCount, TestActor? firstAuthor = null)
    {
        var system = new GameSystem { Id = Guid.NewGuid(), Name = name, CreatedAt = DateTime.UnixEpoch };
        await using var db = Environment.CreateDbContext();
        db.GameSystems.Add(system);
        for (int index = 0; index < reviewCount; index++)
        {
            var author = index == 0 && firstAuthor is not null ? firstAuthor : await Environment.CreateActorAsync("User");
            db.GameSystemReviews.Add(new GameSystemReview
            {
                Id = Guid.NewGuid(),
                GameSystemId = system.Id,
                AuthorId = author.Id,
                Text = "Review",
                Rating = index == 0 ? 5 : 4,
                CreatedAt = DateTime.UnixEpoch,
            });
        }

        await db.SaveChangesAsync();
        return system;
    }
}
