using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class GameSystemRatingQueryEdgeTests : IntegrationTestBase
{
    private readonly QueryProbe _probe = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_probe);

    [Fact]
    public async Task Query_OnMultipleRatedSystems_UsesOneItemReadAndASeparateCatalogCount()
    {
        await SeedAsync(3);
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var statements = new ConcurrentQueue<string>();
        _probe.BeforeRead = sql =>
        {
            if (IsCatalogRead(sql) || ReadsReviews(sql))
                statements.Enqueue(sql);
            return Task.CompletedTask;
        };

        var page = await reader.GetFromJsonAsync<PagedResponse<JsonElement>>("/api/game-systems?PageSize=2");

        Assert.NotNull(page);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.Items.Count);
        Assert.All(page.Items, item => Assert.Equal(1L, item.GetProperty("ratingSummary").GetProperty("ratingCount").GetInt64()));
        Assert.Collection(statements,
            count => Assert.False(ReadsReviews(count)),
            items => Assert.True(ReadsReviews(items)),
            links => Assert.Contains("\"GameSystemLinks\"", links, StringComparison.Ordinal),
            tags => Assert.Contains("\"GameSystemTags\"", tags, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Query_OnRatedSystemDeletedAfterCount_DoesNotReturnItsSummary()
    {
        Guid target = await SeedAsync(1);
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var gate = new AsyncGate();
        int armed = 1;
        _probe.BeforeRead = sql => IsCatalogRead(sql) && ReadsReviews(sql)
            && Interlocked.Exchange(ref armed, 0) == 1 ? gate.EnterAsync() : Task.CompletedTask;

        var query = reader.GetFromJsonAsync<PagedResponse<JsonElement>>("/api/game-systems?PageSize=1");
        try
        {
            await gate.Arrived;
            using var deletion = await staff.DeleteAsync($"/api/game-systems/{target}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }

        var page = await query;
        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
        Assert.Empty(page.Items);
    }

    private static bool IsCatalogRead(string sql) => sql.Contains("\"GameSystems\"", StringComparison.Ordinal);

    private static bool ReadsReviews(string sql) => sql.Contains("\"GameSystemReviews\"", StringComparison.Ordinal);

    private async Task<Guid> SeedAsync(int count)
    {
        var author = await Environment.CreateActorAsync("User");
        await using var db = Environment.CreateDbContext();
        var id = Guid.NewGuid();
        for (int index = 0; index < count; index++)
        {
            var system = new GameSystem { Id = index == 0 ? id : Guid.NewGuid(), Name = $"Rated {index}", CreatedAt = DateTime.UnixEpoch };
            db.GameSystems.Add(system);
            db.GameSystemReviews.Add(new GameSystemReview
            {
                Id = Guid.NewGuid(),
                GameSystemId = system.Id,
                AuthorId = author.Id,
                Rating = 4,
                Text = "Retained review",
                CreatedAt = DateTime.UnixEpoch,
            });
        }

        await db.SaveChangesAsync();
        return id;
    }
}
