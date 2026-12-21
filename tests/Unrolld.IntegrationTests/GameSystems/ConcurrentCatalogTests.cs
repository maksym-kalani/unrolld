using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class ConcurrentCatalogTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();
    private readonly QueryProbe _query = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_query);
    }

    [Fact]
    public async Task Update_OnOverlappingReplacements_CommitsWithoutVersionPreconditions()
    {
        // Arrange
        var original = await SeedAsync();
        using var first = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var second = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var gate = new AsyncGate(2);
        _save.BeforeSave = db => db.ChangeTracker.Entries<GameSystem>().Any(x => x.State == EntityState.Modified)
            ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var left = first.PutAsJsonAsync($"/api/game-systems/{original.Id}",
            new UpdateGameSystemRequest { Name = "left", Description = "left" });
        var right = second.PutAsJsonAsync($"/api/game-systems/{original.Id}",
            new UpdateGameSystemRequest { Name = "right", Description = "right" });
        try
        {
            await gate.Arrived;
            Assert.False(left.IsCompleted);
            Assert.False(right.IsCompleted);
        }
        finally
        {
            gate.Release();
        }
        using var leftResponse = await left;
        using var rightResponse = await right;

        // Assert
        Assert.Equal(HttpStatusCode.OK, leftResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, rightResponse.StatusCode);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.AsNoTracking().SingleAsync();
        Assert.True(stored.Name is "left" or "right");
        Assert.Equal(stored.Name, stored.Description);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
        Assert.Equal(original.Id, stored.Id);
    }

    [Fact]
    public async Task Update_OnDeleteAfterLookup_ReturnsConflictAndPreservesDeletedRecord()
    {
        // Arrange
        var original = await SeedAsync();
        using var moderator = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var gate = new AsyncGate();
        _save.BeforeSave = db => db.ChangeTracker.Entries<GameSystem>().Any(x => x.Property(g => g.Name).IsModified)
            ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var update = moderator.PutAsJsonAsync($"/api/game-systems/{original.Id}", new UpdateGameSystemRequest { Name = "stale" });
        try
        {
            await gate.Arrived;
            Assert.False(update.IsCompleted);
            using var deletion = await admin.DeleteAsync($"/api/game-systems/{original.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var response = await update;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.Name, stored.Name);
        Assert.NotNull(stored.DeletedAt);
    }

    [Fact]
    public async Task GetAll_OnInterleavedWrites_UsesSeparateCountAndItemReadsAndUnfrozenPages()
    {
        // Arrange
        var original = await SeedAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        using var moderator = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var gate = new AsyncGate();
        int armed = 1;
        _query.BeforeRead = sql => sql.Contains("\"GameSystems\"", StringComparison.Ordinal)
            && sql.Contains("LIMIT", StringComparison.Ordinal) && Interlocked.Exchange(ref armed, 0) == 1
                ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var query = client.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems?PageSize=1");
        try
        {
            await gate.Arrived;
            Assert.False(query.IsCompleted);
            using var deletion = await moderator.DeleteAsync($"/api/game-systems/{original.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        var page = await query;

        // Assert
        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
        Assert.Empty(page.Items);
        Assert.Equal(1, page.TotalPages);
        using var restore = await moderator.PostAsync($"/api/game-systems/{original.Id}/restore", null);
        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
        var later = await client.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems?PageSize=1");
        Assert.NotNull(later);
        Assert.Equal(original.Id, Assert.Single(later.Items).Id);
    }

    [Fact]
    public async Task GetAll_OnWriteBetweenPages_CanRepeatAnItemWithoutSnapshotTraversal()
    {
        // Arrange
        var original = await SeedAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        var first = await client.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems?PageSize=1");
        Assert.NotNull(first);
        Assert.Equal(original.Id, Assert.Single(first.Items).Id);
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.GameSystems.Add(new GameSystem { Id = Guid.NewGuid(), Name = "a-before-original", CreatedAt = DateTime.UtcNow });
            await arrange.SaveChangesAsync();
        }

        // Act
        var second = await client.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems?PageSize=1&Page=2");

        // Assert
        Assert.NotNull(second);
        Assert.Equal(1, first.TotalCount);
        Assert.Equal(2, second.TotalCount);
        Assert.Equal(original.Id, Assert.Single(second.Items).Id);
        Assert.True(second.HasPreviousPage);
    }

    private async Task<GameSystem> SeedAsync()
    {
        await using var db = Environment.CreateDbContext();
        db.GameSystems.Add(new GameSystem { Id = Guid.NewGuid(), Name = "original", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return await db.GameSystems.AsNoTracking().SingleAsync();
    }
}
