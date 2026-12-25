using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class GameSystemTagTests : IntegrationTestBase
{
    [Fact]
    public async Task AddTag_OnReservedCharacters_ReturnsLocationThatRemovesExactValue()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var create = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "Tag location" });
        var system = await create.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(system);
        const string Value = " Rules/Print +?#& Україна ";

        // Act
        using var added = await staff.PostAsJsonAsync($"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = Value });

        // Assert
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.Empty(await added.Content.ReadAsByteArrayAsync());
        Assert.NotNull(added.Headers.Location);
        var location = new Uri(staff.BaseAddress!, added.Headers.Location);
        Assert.Equal($"/api/game-systems/{system.Id}/tags", location.AbsolutePath);
        Assert.Empty(location.Fragment);
        Assert.Equal(Value, Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(location.Query)["value"].ToString());
        await using (var before = Environment.CreateDbContext())
            Assert.Equal(Value, (await before.GameSystemTags.AsNoTracking().SingleAsync()).Value);
        using var removed = await staff.DeleteAsync(added.Headers.Location);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.GameSystemTags.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Tags_OnStaffWritesAndExactFilters_PreserveValuesAndCatalogEdits()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var create = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "Tag system" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var system = await create.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(system);
        var values = new[] { " Rules/Print ", "rules/print", "Horror" };

        // Act
        foreach (var value in values)
        {
            using var added = await staff.PostAsJsonAsync($"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = value });
            Assert.Equal(HttpStatusCode.Created, added.StatusCode);
            Assert.Empty(await added.Content.ReadAsByteArrayAsync());
        }
        using var updated = await staff.PutAsJsonAsync($"/api/game-systems/{system.Id}", new UpdateGameSystemRequest { Name = "Edited system" });
        var filtered = await reader.GetFromJsonAsync<PagedResponse<GameSystemResponse>>(
            "/api/game-systems?tags=%20Rules%2FPrint%20&tags=Horror&tags=Horror&SortBy=AverageRating&SortDirection=Desc");
        var wrongCase = await reader.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems?tags=RULES%2FPRINT&tags=Horror");
        var partial = await reader.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems?tags=Rule&tags=Horror");
        using var removed = await staff.DeleteAsync($"/api/game-systems/{system.Id}/tags?value=%20Rules%2FPrint%20");
        using var repeatedRemoval = await staff.DeleteAsync($"/api/game-systems/{system.Id}/tags?value=%20Rules%2FPrint%20");

        // Assert
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.NotNull(filtered);
        Assert.NotNull(wrongCase);
        Assert.NotNull(partial);
        Assert.Empty(wrongCase.Items);
        Assert.Empty(partial.Items);
        var filteredSystem = Assert.Single(filtered.Items);
        Assert.Equal(1, filtered.TotalCount);
        Assert.Equal("Edited system", filteredSystem.Name);
        Assert.Contains(" Rules/Print ", filteredSystem.Tags);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, repeatedRemoval.StatusCode);
        using var detailResponse = await reader.GetAsync($"/api/game-systems/{system.Id}");
        var detail = await detailResponse.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(detail);
        Assert.Equal(2, detail.Tags.Count);
        Assert.Contains("rules/print", detail.Tags);
        Assert.Contains("Horror", detail.Tags);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.GameSystemTags.AsNoTracking().CountAsync(tag => tag.GameSystemId == system.Id));
    }

    [Fact]
    public async Task Tags_OnDuplicateAndInvalidWrites_EnforcePermissionsAndUniqueValues()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var user = await Environment.CreateAuthenticatedClientAsync("User");
        using var create = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "Tag access" });
        var system = await create.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(system);
        using var unauthorized = await user.PostAsJsonAsync($"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = "Denied" });
        using var invalid = await staff.PostAsJsonAsync($"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = new string('x', 65) });
        using var blank = await staff.PostAsJsonAsync($"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = "   " });
        using var first = await staff.PostAsJsonAsync($"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = new string('x', 64) });
        var duplicateTasks = Enumerable.Range(0, 2).Select(_ => staff.PostAsJsonAsync(
            $"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = "same" }));
        var duplicateResponses = await Task.WhenAll(duplicateTasks);

        // Act
        using var upper = await staff.PostAsJsonAsync($"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = "Same" });

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, unauthorized.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(1, duplicateResponses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, duplicateResponses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(HttpStatusCode.Created, upper.StatusCode);
        foreach (var response in duplicateResponses)
            response.Dispose();
        await using var db = Environment.CreateDbContext();
        Assert.Equal(3, await db.GameSystemTags.AsNoTracking().CountAsync(tag => tag.GameSystemId == system.Id));
    }

    [Fact]
    public async Task Tags_OnDeleteAndRestore_RemainAvailableAndCannotBeWrittenWhileDeleted()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var create = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "Recover tags" });
        var system = await create.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(system);
        using var add = await staff.PostAsJsonAsync($"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = "Keep Me" });
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);

        // Act
        using var deleted = await staff.DeleteAsync($"/api/game-systems/{system.Id}");
        using var deniedAdd = await staff.PostAsJsonAsync($"/api/game-systems/{system.Id}/tags", new GameSystemTagRequest { Value = "No" });
        var recovery = await staff.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems?State=Deleted");
        using var restored = await staff.PostAsync($"/api/game-systems/{system.Id}/restore", null);
        var filtered = await reader.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems?tags=Keep%20Me");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deniedAdd.StatusCode);
        Assert.NotNull(recovery);
        Assert.Contains(recovery.Items, item => item.Id == system.Id && item.Tags.Contains("Keep Me"));
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        Assert.NotNull(filtered);
        Assert.Contains(filtered.Items, item => item.Id == system.Id && item.Tags.Contains("Keep Me"));
    }
}
