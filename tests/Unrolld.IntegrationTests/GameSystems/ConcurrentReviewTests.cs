using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.GameSystemReview;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class ConcurrentReviewTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();
    private readonly QueryProbe _query = new();
    private readonly GameSystem _system = new() { Id = Guid.NewGuid(), Name = "Original", CreatedAt = DateTime.UnixEpoch };
    private readonly Guid _reviewId = Guid.NewGuid();
    private string Collection => $"/api/game-systems/{_system.Id}/reviews";

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.AddRange([_save, _query]);

    [Fact]
    public async Task Query_OnParentHiddenAfterCount_ExcludesReviewsFromItemRead()
    {
        // Arrange
        using var author = await SeedAsync(true);
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var gate = new AsyncGate();
        _query.BeforeRead = sql => sql.Contains("\"GameSystemReviews\"", StringComparison.Ordinal)
            && sql.Contains("LIMIT", StringComparison.Ordinal) ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var read = author.GetFromJsonAsync<PagedResponse<GameSystemReviewResponse>>(Collection);
        try
        {
            await gate.Arrived;
            using var deletion = await staff.DeleteAsync($"/api/game-systems/{_system.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        var page = await read;

        // Assert
        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
        Assert.Empty(page.Items);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(_reviewId, (await db.GameSystemReviews.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleAsync()).Id);
    }

    [Fact]
    public async Task Create_OnConcurrentFirstPosts_CommitsOneReviewAndDirectsOtherRequestToEdit()
    {
        // Arrange
        using var author = await SeedAsync(false);
        var gate = new AsyncGate(2);
        _save.BeforeSave = db => db.ChangeTracker.Entries<GameSystemReview>().Any() ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var first = author.PostAsJsonAsync(Collection, new CreateGameSystemReviewRequest { Rating = 1, Text = "First" });
        var second = author.PostAsJsonAsync(Collection, new CreateGameSystemReviewRequest { Rating = 5, Text = "Second" });
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        using var left = await first;
        using var right = await second;

        // Assert
        HttpResponseMessage[] responses = [left, right];
        var created = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        var conflict = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(conflict, HttpStatusCode.Conflict);
        Assert.Contains("Edit your existing review.", await conflict.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var winner = await created.Content.ReadFromJsonAsync<GameSystemReviewResponse>();
        Assert.NotNull(winner);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystemReviews.AsNoTracking().SingleAsync();
        Assert.Equal((winner.Id, winner.Rating, winner.Text), (stored.Id, stored.Rating, stored.Text));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_OnConcurrentEditOrRemoval_RejectsStaleReplacement(bool remove)
    {
        // Arrange
        using var author = await SeedAsync(true);
        var gate = PauseFirstReviewWrite();
        string route = $"{Collection}/{_reviewId}";

        // Act
        var stale = author.PutAsJsonAsync(route, new UpdateGameSystemReviewRequest { Rating = 1, Text = "Original" });
        try
        {
            await gate.Arrived;
            using var winner = remove
                ? await author.DeleteAsync(route)
                : await author.PutAsJsonAsync(route, new UpdateGameSystemReviewRequest { Rating = 4, Text = "Winner" });
            Assert.Equal(remove ? HttpStatusCode.NoContent : HttpStatusCode.OK, winner.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var response = await stale;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystemReviews.AsNoTracking().SingleOrDefaultAsync();
        if (remove)
            Assert.Null(stored);
        else
        {
            Assert.NotNull(stored);
            Assert.Equal((4, "Winner"), (stored.Rating, stored.Text));
        }
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Write_OnParentDeletedAfterLookup_RollsBackReviewChange(string method)
    {
        // Arrange
        using var author = await SeedAsync(method != "POST");
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var gate = PauseFirstReviewWrite();

        // Act
        var write = method switch
        {
            "POST" => author.PostAsJsonAsync(Collection, new CreateGameSystemReviewRequest { Rating = 3, Text = "New" }),
            "PUT" => author.PutAsJsonAsync($"{Collection}/{_reviewId}", new UpdateGameSystemReviewRequest { Rating = 5, Text = "New" }),
            _ => author.DeleteAsync($"{Collection}/{_reviewId}"),
        };
        try
        {
            await gate.Arrived;
            using var deletion = await staff.DeleteAsync($"/api/game-systems/{_system.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var response = await write;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        var parent = await db.GameSystems.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleAsync();
        Assert.NotNull(parent.DeletedAt);
        var stored = await db.GameSystemReviews.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleOrDefaultAsync();
        if (method == "POST")
            Assert.Null(stored);
        else
        {
            Assert.NotNull(stored);
            Assert.Equal((_reviewId, 1, "Original"), (stored.Id, stored.Rating, stored.Text));
        }
    }

    [Fact]
    public async Task Create_OnConcurrentCatalogEdit_PreservesUpdatedDetails()
    {
        // Arrange
        using var author = await SeedAsync(false);
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var gate = PauseFirstReviewWrite();

        // Act
        var write = author.PostAsJsonAsync(Collection, new CreateGameSystemReviewRequest { Rating = 4, Text = "Review" });
        try
        {
            await gate.Arrived;
            using var update = await staff.PutAsJsonAsync($"/api/game-systems/{_system.Id}",
                new UpdateGameSystemRequest { Name = "New", Description = "Revised" });
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var response = await write;

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var parent = await db.GameSystems.AsNoTracking().SingleAsync();
        Assert.Equal(("New", "Revised"), (parent.Name, parent.Description));
        Assert.Equal(parent.Id, (await db.GameSystemReviews.AsNoTracking().SingleAsync()).GameSystemId);
    }

    private AsyncGate PauseFirstReviewWrite()
    {
        var gate = new AsyncGate();
        int armed = 1;
        _save.BeforeSave = db => db.ChangeTracker.Entries<GameSystemReview>().Any() && Interlocked.Exchange(ref armed, 0) == 1
            ? gate.EnterAsync() : Task.CompletedTask;
        return gate;
    }

    private async Task<HttpClient> SeedAsync(bool withReview)
    {
        var author = await Environment.CreateActorAsync("User");
        await using var db = Environment.CreateDbContext();
        db.GameSystems.Add(_system);
        if (withReview)
            db.GameSystemReviews.Add(new GameSystemReview
            {
                Id = _reviewId,
                GameSystemId = _system.Id,
                AuthorId = author.Id,
                Rating = 1,
                Text = "Original",
                CreatedAt = DateTime.UnixEpoch,
            });
        await db.SaveChangesAsync();
        return Environment.CreateBearerClient(await Environment.LoginAsync(author));
    }
}
