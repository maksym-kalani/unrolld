using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data;
using Unrolld.Data.Configurations;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class GameSystemLinkTests : IntegrationTestBase
{
    private static readonly string[] LinkProperties = ["name", "url"];
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);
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
        using var created = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest
        {
            Name = "Linked system",
            Links = links.Select(link => new GameSystemLinkRequest { Name = link.Name, Url = link.Url }).ToArray()
        });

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
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.AsNoTracking().Include(system => system.Links).SingleAsync();
        Assert.Equal(links.Length, stored.Links.Count);
        Assert.Equal(stored.Links.Count, stored.Links.Select(link => link.Id).Distinct().Count());
        Assert.All(stored.Links, link =>
        {
            Assert.NotEqual(Guid.Empty, link.Id);
            Assert.Equal(stored.Id, link.GameSystemId);
        });
        Assert.Equal(links.Select(link => (link.Name, link.Url)).OrderBy(link => link.Name).ThenBy(link => link.Url),
            stored.Links.Select(link => (link.Name, link.Url)).OrderBy(link => link.Name).ThenBy(link => link.Url));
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
        await using var originalDb = Environment.CreateDbContext();
        var originalLinkIds = await originalDb.GameSystemLinks.AsNoTracking().Select(link => link.Id).ToArrayAsync();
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
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.AsNoTracking().Include(system => system.Links).SingleAsync();
        Assert.Equal(id, stored.Id);
        Assert.Equal(before.GetProperty("createdAt").GetDateTime(), stored.CreatedAt);
        Assert.Equal(expected.Length, stored.Links.Count);
        Assert.All(stored.Links, link => Assert.Equal(id, link.GameSystemId));
        Assert.Equal(stored.Links.Count, await db.GameSystemLinks.CountAsync());
        Assert.All(stored.Links, link =>
        {
            Assert.NotEqual(Guid.Empty, link.Id);
            Assert.DoesNotContain(link.Id, originalLinkIds);
        });
        Assert.Equal(expected.Select(link => (link.Name, link.Url)).OrderBy(link => link.Name),
            stored.Links.Select(link => (link.Name, link.Url)).OrderBy(link => link.Name));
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
        "[{\"url\":\"https://example.test\"}]",
        "[{\"name\":\"Name\"}]",
        "[{\"name\":\"\",\"url\":\"https://example.test\"}]",
        "[{\"name\":\"Name\",\"url\":\"\"}]",
        "[{\"name\":\"Name\",\"url\":null}]",
        "[{\"name\":\"bad\\u0000name\",\"url\":\"https://example.test\"}]",
        JsonSerializer.Serialize(new[] { new { name = new string('n', 201), url = "https://example.test" } }),
        JsonSerializer.Serialize(new[] { new { name = "Name", url = "https://example.test/" + new string('u', 2001 - "https://example.test/".Length) } }),
        "[{\"name\":\"Name\",\"url\":\"/relative\"}]",
        "[{\"name\":\"Name\",\"url\":\"ftp://example.test\"}]",
        "[{\"name\":\"Name\",\"url\":\"https://\"}]",
        "[{\"name\":\"Valid\",\"url\":\"https://example.test\"},{\"name\":\"Invalid\",\"url\":\"/relative\"}]"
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
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.AsNoTracking().Include(system => system.Links).SingleAsync();
        Assert.Equal(id, stored.Id);
        Assert.Equal("Original", stored.Name);
        Assert.Equal("Keep", stored.Description);
        Assert.Equal("Keep", Assert.Single(stored.Links).Name);
        Assert.Equal(1, await db.GameSystemLinks.CountAsync());
    }

    [Fact]
    public async Task Update_OnLinkOnlyDeleteRace_ReturnsConflictAndPreservesDeletedRecord()
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var setup = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest
        {
            Name = "Same",
            Description = "Keep",
            Links = [new() { Name = "Old", Url = "https://example.test/old" }]
        });
        var original = await setup.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(original);
        var gate = new AsyncGate();
        var armed = 1;
        _save.BeforeSave = db => db.ChangeTracker.Entries<Unrolld.Data.Entities.GameSystem>()
            .Any(entry => entry.Property(system => system.DeletedAt).IsModified)
            && Interlocked.Exchange(ref armed, 0) == 1 ? gate.EnterAsync() : Task.CompletedTask;
        var update = staff.PutAsJsonAsync($"/api/game-systems/{original.Id}", new UpdateGameSystemRequest
        {
            Name = original.Name,
            Description = original.Description,
            Links = [new() { Name = "New", Url = "https://example.test/new" }]
        });
        try
        {
            await gate.Arrived;
            Assert.False(update.IsCompleted);
            using var deletion = await staff.DeleteAsync($"/api/game-systems/{original.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var response = await update;

        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName])
            .AsNoTracking().Include(system => system.Links).SingleAsync();
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.Name, stored.Name);
        Assert.Equal(original.Description, stored.Description);
        Assert.NotNull(stored.DeletedAt);
        Assert.Equal("Old", Assert.Single(stored.Links).Name);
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
