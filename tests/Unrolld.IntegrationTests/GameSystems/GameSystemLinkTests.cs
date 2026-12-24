using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data;
using Unrolld.Data.Configurations;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class GameSystemLinkTests : IntegrationTestBase
{
    private static readonly string[] LinkProperties = ["name", "url"];
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task Create_OnLinks_PreservesExactValuesInWriteDetailAndList(int count)
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var links = new[]
        {
            (Name: "  Rules and Reference  ", Url: "HTTPS://Example.TEST/Rules%20Book?Mode=Full#Intro"),
            (Name: new string('n', 200), Url: "https://example.test/" + new string('u', 2000 - "https://example.test/".Length)),
            (Name: "  Rules and Reference  ", Url: "http://localhost:8080/Other")
        }.Take(count).ToArray();
        var json = JsonSerializer.Serialize(new
        {
            name = "Linked system",
            links = links.Select(link => new { name = link.Name, url = link.Url })
        });
        using var body = new StringContent(json, Encoding.UTF8, "application/json");

        using var created = await staff.PostAsync("/api/game-systems", body);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var write = await created.Content.ReadFromJsonAsync<JsonElement>();
        AssertLinks(write, links);
        Assert.False(write.TryGetProperty("ratingSummary", out _));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var detail = await reader.GetFromJsonAsync<JsonElement>(created.Headers.Location);
        AssertLinks(detail, links);
        Assert.Empty(detail.GetProperty("attachments").EnumerateArray());
        Assert.Equal(0, detail.GetProperty("ratingSummary").GetProperty("ratingCount").GetInt64());
        foreach (var sort in new[] { "Name", "RatingCount", "AverageRating" })
        {
            var page = await reader.GetFromJsonAsync<PagedResponse<JsonElement>>($"/api/game-systems?SortBy={sort}");
            Assert.NotNull(page);
            var item = Assert.Single(page.Items);
            AssertLinks(item, links);
            Assert.False(item.TryGetProperty("attachments", out _));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"links\":null")]
    [InlineData(",\"links\":[]")]
    [InlineData(",\"links\":[{\"name\":\"New\",\"url\":\"http://example.test/new\"}]")]
    public async Task Update_OnFullReplacement_ReplacesOrClearsPersistedLinks(string linksProperty)
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var originalBody = new StringContent(
            "{\"name\":\"Original\",\"links\":[{\"name\":\"Old\",\"url\":\"https://example.test/old\"}]}",
            Encoding.UTF8, "application/json");
        using var original = await staff.PostAsync("/api/game-systems", originalBody);
        Assert.Equal(HttpStatusCode.Created, original.StatusCode);
        var before = await staff.GetFromJsonAsync<JsonElement>(original.Headers.Location);
        var id = before.GetProperty("id").GetGuid();
        using var replacementBody = new StringContent("{\"name\":\"Replacement\"" + linksProperty + "}",
            Encoding.UTF8, "application/json");

        using var replacement = await staff.PutAsync($"/api/game-systems/{id}", replacementBody);

        Assert.Equal(HttpStatusCode.OK, replacement.StatusCode);
        var expected = linksProperty.Contains("New", StringComparison.Ordinal)
            ? new[] { (Name: "New", Url: "http://example.test/new") } : [];
        var write = await replacement.Content.ReadFromJsonAsync<JsonElement>();
        AssertLinks(write, expected);
        Assert.Equal(before.GetProperty("createdAt").GetDateTime(), write.GetProperty("createdAt").GetDateTime());
        Assert.False(write.TryGetProperty("ratingSummary", out _));
        AssertLinks(await staff.GetFromJsonAsync<JsonElement>($"/api/game-systems/{id}"), expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"links\":null")]
    [InlineData(",\"links\":[]")]
    public async Task Create_OnEmptyCollectionForms_ReturnsEmptyLinks(string linksProperty)
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var body = new StringContent("{\"name\":\"Empty\"" + linksProperty + "}", Encoding.UTF8, "application/json");

        using var response = await staff.PostAsync("/api/game-systems", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertLinks(await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    public static TheoryData<string> InvalidLinks => new()
    {
        "[null]",
        "[{\"name\":\"bad\\u0000name\",\"url\":\"https://example.test\"}]",
        JsonSerializer.Serialize(new[] { new { name = new string('n', 201), url = "https://example.test" } }),
        "[{\"name\":\"Name\",\"url\":\"ftp://example.test\"}]",
        "[{\"name\":\"Name\",\"url\":\"https://\"}]"
    };

    [Theory]
    [MemberData(nameof(InvalidLinks))]
    public async Task Write_OnInvalidNestedLink_RejectsWithoutChangingStoredRows(string links)
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var originalBody = new StringContent(
            "{\"name\":\"Original\",\"description\":\"Keep\",\"links\":[{\"name\":\"Keep\",\"url\":\"https://example.test/keep\"}]}",
            Encoding.UTF8, "application/json");
        using var original = await staff.PostAsync("/api/game-systems", originalBody);
        Assert.Equal(HttpStatusCode.Created, original.StatusCode);
        var before = await original.Content.ReadFromJsonAsync<JsonElement>();
        var id = before.GetProperty("id").GetGuid();
        using var createBody = new StringContent("{\"name\":\"Invalid\",\"links\":" + links + "}", Encoding.UTF8, "application/json");
        using var updateBody = new StringContent("{\"name\":\"Changed\",\"description\":\"Changed\",\"links\":" + links + "}", Encoding.UTF8, "application/json");

        using var create = await staff.PostAsync("/api/game-systems", createBody);
        using var update = await staff.PutAsync($"/api/game-systems/{id}", updateBody);

        await HttpAssert.ProblemAsync(create, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(update, HttpStatusCode.BadRequest);
        var detail = await staff.GetFromJsonAsync<JsonElement>($"/api/game-systems/{id}");
        Assert.Equal("Original", detail.GetProperty("name").GetString());
        Assert.Equal("Keep", detail.GetProperty("description").GetString());
        AssertLinks(detail, ("Keep", "https://example.test/keep"));
        var page = await staff.GetFromJsonAsync<PagedResponse<JsonElement>>("/api/game-systems");
        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task UpdateAsync_OnDirectServiceReplacement_ValidatesBeforeTrackedChangesAndReplacesLinks(int form)
    {
        await using var scope = Environment.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IGameSystemService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var original = await service.CreateAsync(new CreateGameSystemRequest
        {
            Name = "Original",
            Description = "Keep",
            Links = [new() { Name = "Old", Url = "https://example.test/old" }]
        });
        var invalid = new GameSystemLinkRequest { Name = "Invalid", Url = "/relative" };

        await Assert.ThrowsAsync<BusinessValidationException>(() => service.UpdateAsync(original.Id,
            new UpdateGameSystemRequest { Name = "Invalid", Description = "Changed", Links = [invalid] }));
        await Assert.ThrowsAsync<BusinessValidationException>(() => service.CreateAsync(
            new CreateGameSystemRequest { Name = "Invalid", Links = [invalid] }));

        var tracked = Assert.Single(db.ChangeTracker.Entries<Unrolld.Data.Entities.GameSystem>());
        Assert.Equal("Original", tracked.Entity.Name);
        Assert.Equal("Keep", tracked.Entity.Description);
        Assert.Equal("Old", Assert.Single(tracked.Entity.Links).Name);
        Assert.All(db.ChangeTracker.Entries(), entry => Assert.Equal(EntityState.Unchanged, entry.State));
        var request = new UpdateGameSystemRequest { Name = "Replacement" };
        if (form == 1)
            request.Links = null;
        if (form == 2)
            request.Links = [];
        if (form == 3)
            request.Links = [new() { Name = "New", Url = "http://example.test/new" }];

        var response = await service.UpdateAsync(original.Id, request);

        Assert.NotNull(response);
        Assert.Equal(form == 3 ? 1 : 0, response.Links.Count);
        await using var verification = Environment.CreateDbContext();
        var stored = await verification.GameSystems.AsNoTracking().Include(system => system.Links).SingleAsync();
        Assert.Equal("Replacement", stored.Name);
        Assert.Equal(form == 3 ? 1 : 0, stored.Links.Count);
        if (form == 3)
            Assert.Equal("New", Assert.Single(stored.Links).Name);
        Assert.Equal(stored.Links.Count, await verification.GameSystemLinks.CountAsync());
    }

    [Fact]
    public async Task DeleteAndRestore_OnLinkedSystem_RetainsRowsAndRestoresVisibility()
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var created = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest
        {
            Name = "Linked",
            Links = [new() { Name = "Rules", Url = "https://example.test/rules" }]
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var original = await created.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(original);

        using var deleted = await staff.DeleteAsync($"/api/game-systems/{original.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var hidden = await reader.GetAsync($"/api/game-systems/{original.Id}");
        await HttpAssert.ProblemAsync(hidden, HttpStatusCode.NotFound);
        var active = await reader.GetFromJsonAsync<PagedResponse<JsonElement>>("/api/game-systems");
        Assert.NotNull(active);
        Assert.Empty(active.Items);
        using var denied = await reader.GetAsync("/api/game-systems?State=Deleted");
        await HttpAssert.ProblemAsync(denied, HttpStatusCode.Forbidden);
        var recovery = await staff.GetFromJsonAsync<PagedResponse<JsonElement>>("/api/game-systems?State=Deleted");
        Assert.NotNull(recovery);
        AssertLinks(Assert.Single(recovery.Items), ("Rules", "https://example.test/rules"));
        await using (var db = Environment.CreateDbContext())
        {
            Assert.Empty(await db.GameSystemLinks.AsNoTracking().ToListAsync());
            var retained = Assert.Single(await db.GameSystemLinks
                .IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().ToListAsync());
            Assert.Equal(original.Id, retained.GameSystemId);
            Assert.Equal("Rules", retained.Name);
        }
        using var restored = await staff.PostAsync($"/api/game-systems/{original.Id}/restore", null);
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        AssertLinks(await reader.GetFromJsonAsync<JsonElement>($"/api/game-systems/{original.Id}"),
            ("Rules", "https://example.test/rules"));
    }

    private static void AssertLinks(JsonElement response, params (string Name, string Url)[] expected)
    {
        var links = response.GetProperty("links").EnumerateArray().ToArray();
        Assert.Equal(expected.OrderBy(link => link.Name, StringComparer.Ordinal).ThenBy(link => link.Url, StringComparer.Ordinal),
            links.Select(link => (Name: link.GetProperty("name").GetString()!, Url: link.GetProperty("url").GetString()!))
                .OrderBy(link => link.Name, StringComparer.Ordinal).ThenBy(link => link.Url, StringComparer.Ordinal));
        Assert.All(links, link => Assert.Equal(LinkProperties,
            link.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)));
    }
}
