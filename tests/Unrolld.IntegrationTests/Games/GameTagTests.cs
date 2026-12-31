using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Game;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Games;

public sealed class GameTagTests : IntegrationTestBase
{
    [Fact]
    public async Task Create_OnInitialTags_SavesExactValuesOrRejectsTheWholeGame()
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var request = new CreateGameRequest { Name = "Tagged", Tags = ["RPG", "rpg"] };
        using var result = await staff.PostAsJsonAsync("/api/games", request);
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var game = await result.Content.ReadFromJsonAsync<GameResponse>();
        Assert.Equal(request.Tags, game!.Tags);
        foreach (var invalid in new[] { "RPG", " ", new string('x', 65) })
        {
            request.Name = "Rejected";
            request.Tags = ["RPG", invalid];
            using var rejected = await staff.PostAsJsonAsync("/api/games", request);
            await HttpAssert.ProblemAsync(rejected, HttpStatusCode.BadRequest);
        }
        await using var db = Environment.CreateDbContext();
        Assert.Equal(game.Id, await db.Games.Select(item => item.Id).SingleAsync());
        Assert.Equal(2, await db.GameTags.CountAsync());
    }

    [Fact]
    public async Task AddTag_OnReservedCharacters_ReturnsLocationThatRemovesExactValue()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var create = await staff.PostAsJsonAsync("/api/games", new CreateGameRequest { Name = "Tag location" });
        var game = await create.Content.ReadFromJsonAsync<GameResponse>();
        Assert.NotNull(game);
        const string Value = " Rules/Print +?#& Україна ";

        // Act
        using var added = await staff.PostAsJsonAsync($"/api/games/{game.Id}/tags", new GameTagRequest { Value = Value });

        // Assert
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.Empty(await added.Content.ReadAsByteArrayAsync());
        Assert.NotNull(added.Headers.Location);
        var location = new Uri(staff.BaseAddress!, added.Headers.Location);
        Assert.Equal($"/api/games/{game.Id}/tags", location.AbsolutePath);
        Assert.Empty(location.Fragment);
        Assert.Equal(Value, Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(location.Query)["value"].ToString());
        await using (var before = Environment.CreateDbContext())
            Assert.Equal(Value, (await before.GameTags.AsNoTracking().SingleAsync()).Value);
        using var removed = await staff.DeleteAsync(added.Headers.Location);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.GameTags.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Tags_OnStaffWritesAndExactFilters_PreserveValuesAndCatalogEdits()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var create = await staff.PostAsJsonAsync("/api/games", new CreateGameRequest { Name = "Tag game" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var game = await create.Content.ReadFromJsonAsync<GameResponse>();
        Assert.NotNull(game);
        var values = new[] { " Rules/Print ", "rules/print", "Horror" };

        // Act
        foreach (var value in values)
        {
            using var added = await staff.PostAsJsonAsync($"/api/games/{game.Id}/tags", new GameTagRequest { Value = value });
            Assert.Equal(HttpStatusCode.Created, added.StatusCode);
            Assert.Empty(await added.Content.ReadAsByteArrayAsync());
        }
        using var updated = await staff.PutAsJsonAsync($"/api/games/{game.Id}", new UpdateGameRequest { Name = "Edited game" });
        var filtered = await reader.GetFromJsonAsync<PagedResponse<GameResponse>>(
            "/api/games?tags=%20Rules%2FPrint%20&tags=Horror&tags=Horror&SortBy=AverageRating&SortDirection=Desc");
        var wrongCase = await reader.GetFromJsonAsync<PagedResponse<GameResponse>>("/api/games?tags=RULES%2FPRINT&tags=Horror");
        var partial = await reader.GetFromJsonAsync<PagedResponse<GameResponse>>("/api/games?tags=Rule&tags=Horror");
        using var removed = await staff.DeleteAsync($"/api/games/{game.Id}/tags?value=%20Rules%2FPrint%20");
        using var repeatedRemoval = await staff.DeleteAsync($"/api/games/{game.Id}/tags?value=%20Rules%2FPrint%20");

        // Assert
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.NotNull(filtered);
        Assert.NotNull(wrongCase);
        Assert.NotNull(partial);
        Assert.Empty(wrongCase.Items);
        Assert.Empty(partial.Items);
        var filteredGame = Assert.Single(filtered.Items);
        Assert.Equal(1, filtered.TotalCount);
        Assert.Equal("Edited game", filteredGame.Name);
        Assert.Contains(" Rules/Print ", filteredGame.Tags);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, repeatedRemoval.StatusCode);
        using var detailResponse = await reader.GetAsync($"/api/games/{game.Id}");
        var detail = await detailResponse.Content.ReadFromJsonAsync<GameResponse>();
        Assert.NotNull(detail);
        Assert.Equal(2, detail.Tags.Count);
        Assert.Contains("rules/print", detail.Tags);
        Assert.Contains("Horror", detail.Tags);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.GameTags.AsNoTracking().CountAsync(tag => tag.GameId == game.Id));
    }

    [Fact]
    public async Task Tags_OnDuplicateAndInvalidWrites_EnforcePermissionsAndUniqueValues()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var user = await Environment.CreateAuthenticatedClientAsync("User");
        using var create = await staff.PostAsJsonAsync("/api/games", new CreateGameRequest { Name = "Tag access" });
        var game = await create.Content.ReadFromJsonAsync<GameResponse>();
        Assert.NotNull(game);
        using var unauthorized = await user.PostAsJsonAsync($"/api/games/{game.Id}/tags", new GameTagRequest { Value = "Denied" });
        using var invalid = await staff.PostAsJsonAsync($"/api/games/{game.Id}/tags", new GameTagRequest { Value = new string('x', 65) });
        using var blank = await staff.PostAsJsonAsync($"/api/games/{game.Id}/tags", new GameTagRequest { Value = "   " });
        using var first = await staff.PostAsJsonAsync($"/api/games/{game.Id}/tags", new GameTagRequest { Value = new string('x', 64) });
        var duplicateTasks = Enumerable.Range(0, 2).Select(_ => staff.PostAsJsonAsync(
            $"/api/games/{game.Id}/tags", new GameTagRequest { Value = "same" }));
        var duplicateResponses = await Task.WhenAll(duplicateTasks);

        // Act
        using var upper = await staff.PostAsJsonAsync($"/api/games/{game.Id}/tags", new GameTagRequest { Value = "Same" });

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
        Assert.Equal(3, await db.GameTags.AsNoTracking().CountAsync(tag => tag.GameId == game.Id));
    }

    [Fact]
    public async Task Tags_OnDeleteAndRestore_RemainAvailableAndCannotBeWrittenWhileDeleted()
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var create = await staff.PostAsJsonAsync("/api/games", new CreateGameRequest { Name = "Recover tags" });
        var game = await create.Content.ReadFromJsonAsync<GameResponse>();
        Assert.NotNull(game);
        using var add = await staff.PostAsJsonAsync($"/api/games/{game.Id}/tags", new GameTagRequest { Value = "Keep Me" });
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);

        // Act
        using var deleted = await staff.DeleteAsync($"/api/games/{game.Id}");
        using var deniedAdd = await staff.PostAsJsonAsync($"/api/games/{game.Id}/tags", new GameTagRequest { Value = "No" });
        var recovery = await staff.GetFromJsonAsync<PagedResponse<GameResponse>>("/api/games?State=Deleted");
        using var restored = await staff.PostAsync($"/api/games/{game.Id}/restore", null);
        var filtered = await reader.GetFromJsonAsync<PagedResponse<GameResponse>>("/api/games?tags=Keep%20Me");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deniedAdd.StatusCode);
        Assert.NotNull(recovery);
        Assert.Contains(recovery.Items, item => item.Id == game.Id && item.Tags.Contains("Keep Me"));
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        Assert.NotNull(filtered);
        Assert.Contains(filtered.Items, item => item.Id == game.Id && item.Tags.Contains("Keep Me"));
    }
}
