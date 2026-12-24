using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class DiscoveryTests : IntegrationTestBase
{
    private readonly QueryProbe _probe = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_probe);

    [Theory]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Moderator", HttpStatusCode.OK)]
    [InlineData("User", HttpStatusCode.OK)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("invalid", HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.Forbidden)]
    [InlineData("Visitor", HttpStatusCode.Forbidden)]
    public async Task Get_OnCallerRole_EnforcesBothReadRoutes(string? role, HttpStatusCode status)
    {
        // Arrange
        var rows = await SeedAsync(["entry"]);
        string? actorRole = role == "invalid" ? null : role;
        using var client = await Environment.CreateRoleClientAsync(actorRole);
        if (role == "invalid")
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");

        // Act
        using var list = await client.GetAsync("/api/game-systems");
        using var detail = await client.GetAsync($"/api/game-systems/{rows[0].Id}");

        // Assert
        Assert.Equal(status, list.StatusCode);
        Assert.Equal(status, detail.StatusCode);
        if (status != HttpStatusCode.OK)
        {
            await HttpAssert.ProblemAsync(list, status);
            await HttpAssert.ProblemAsync(detail, status);
            return;
        }
        var item = await detail.Content.ReadFromJsonAsync<GameSystemDetailResponse>();
        Assert.NotNull(item);
        Assert.Equal(rows[0].Id, item.Id);
        Assert.Equal(rows[0].Name, item.Name);
        Assert.Equal(rows[0].Description, item.Description);
        Assert.Equal(rows[0].CreatedAt, item.CreatedAt);
        Assert.Empty(item.Attachments);
        using var listJson = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        using var detailJson = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
        var listed = Assert.Single(listJson.RootElement.GetProperty("items").EnumerateArray());
        string[] listFields = ["artworkId", "createdAt", "description", "id", "links", "logoId", "name", "ratingSummary", "tags"];
        string[] detailFields = ["artworkId", "attachments", "createdAt", "description", "id", "links", "logoId", "name", "ratingSummary", "tags"];
        Assert.Equal(listFields, listed.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Equal(detailFields, detailJson.RootElement.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Empty(detailJson.RootElement.GetProperty("attachments").EnumerateArray());
        foreach (var result in new[] { listed, detailJson.RootElement })
        {
            Assert.Empty(result.GetProperty("links").EnumerateArray());
            Assert.Empty(result.GetProperty("tags").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, result.GetProperty("logoId").ValueKind);
            Assert.Equal(JsonValueKind.Null, result.GetProperty("artworkId").ValueKind);
        }
        Assert.True(list.Headers.CacheControl?.Private);
        Assert.True(list.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Get_OnAttachmentsForMultipleSystems_OrdersOnlyTheSelectedSystemsPdfs()
    {
        // Arrange
        var systems = await SeedAsync(["selected", "other"]);
        var actor = await Environment.CreateActorAsync("Moderator");
        var older = DateTime.UnixEpoch;
        var newer = older.AddDays(1);
        Guid[] expectedIds =
        [
            Guid.Parse("00000000-0000-0000-0000-000000000002"),
            Guid.Parse("00000000-0000-0000-0000-000000000003"),
            Guid.Parse("00000000-0000-0000-0000-000000000001"),
        ];
        await using (var db = Environment.CreateDbContext())
        {
            db.StoredFiles.AddRange(
                Attachment(expectedIds[2], systems[0].Id, older),
                Attachment(expectedIds[1], systems[0].Id, newer),
                Attachment(expectedIds[0], systems[0].Id, newer),
                Attachment(Guid.NewGuid(), systems[1].Id, newer));
            await db.SaveChangesAsync();
        }
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        var detail = await client.GetFromJsonAsync<GameSystemDetailResponse>($"/api/game-systems/{systems[0].Id}");

        // Assert
        Assert.NotNull(detail);
        Assert.Equal(expectedIds, detail.Attachments.Select(x => x.Id));

        StoredFile Attachment(Guid id, Guid systemId, DateTime createdAt) => new()
        {
            Id = id,
            Kind = StoredFileKind.Attachment,
            GameSystemId = systemId,
            UploaderId = actor.Id,
            BlobKey = Guid.NewGuid(),
            FileName = "sheet.pdf",
            MediaType = "application/pdf",
            Size = 20,
            CreatedAt = createdAt,
        };
    }

    [Theory]
    [InlineData(null, 8)]
    [InlineData("", 8)]
    [InlineData("  ", 8)]
    [InlineData("AlPhA", 2)]
    [InlineData(" alpha ", 1)]
    [InlineData("description-only", 0)]
    [InlineData("%", 1)]
    [InlineData("_", 1)]
    [InlineData("\\", 1)]
    [InlineData("Ж", 0)]
    [InlineData("ж", 0)]
    public async Task Query_OnNameFilter_UsesPostgresLiteralSubstringWithoutTrimming(string? name, int count)
    {
        // Arrange
        await SeedAsync(["alpha", " alpha ", "percent%", "under_score", "back\\slash", "Жук", "other", "plain"]);
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        using var response = await client.GetAsync("/api/game-systems" + (name is null ? "" : "?Name=" + Uri.EscapeDataString(name)));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResponse<GameSystemResponse>>();
        Assert.NotNull(page);
        Assert.Equal(count, page.TotalCount);
        Assert.Equal(count, page.Items.Count);
    }

    [Theory]
    [InlineData("Name", "Asc")]
    [InlineData("nAmE", "Desc")]
    [InlineData("CreatedAt", "Asc")]
    [InlineData("createdat", "Desc")]
    [InlineData("", "Desc")]
    [InlineData("  ", "Desc")]
    public async Task Query_OnSort_UsesPrimaryDirectionAndAscendingPostgresUuidTies(string field, string direction)
    {
        // Arrange
        var rows = await SeedAsync(["z", "a", "a", "m"]);
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        bool byTime = field.Equals("CreatedAt", StringComparison.OrdinalIgnoreCase);
        bool descending = !string.IsNullOrWhiteSpace(field) && direction == "Desc";
        IOrderedEnumerable<GameSystem> primary;
        if (byTime)
            primary = descending ? rows.OrderByDescending(x => x.CreatedAt) : rows.OrderBy(x => x.CreatedAt);
        else
            primary = descending ? rows.OrderByDescending(x => x.Name, StringComparer.Ordinal) : rows.OrderBy(x => x.Name, StringComparer.Ordinal);
        var expected = primary.ThenBy(x => x.Id);

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<GameSystemResponse>>(
            $"/api/game-systems?SortBy={Uri.EscapeDataString(field)}&SortDirection={direction}&PageSize=2");
        var second = await client.GetFromJsonAsync<PagedResponse<GameSystemResponse>>(
            $"/api/game-systems?SortBy={Uri.EscapeDataString(field)}&SortDirection={direction}&PageSize=2&Page=2");

        // Assert
        Assert.NotNull(page);
        Assert.NotNull(second);
        Assert.Equal(expected.Select(x => x.Id), page.Items.Concat(second.Items).Select(x => x.Id));
        Assert.Equal(4, page.TotalCount);
        Assert.Equal(4, second.TotalCount);
    }

    [Theory]
    [InlineData(1, 20, 20)]
    [InlineData(1, 1, 1)]
    [InlineData(1, 100, 100)]
    [InlineData(2, 100, 1)]
    [InlineData(3, 100, 0)]
    public async Task Query_OnPageControls_ReturnsSerializedEnvelopeAndRetainedTotals(int number, int size, int itemCount)
    {
        // Arrange
        await SeedAsync(Enumerable.Range(0, 101).Select(i => $"entry{i:D3}").ToArray());
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        string query = number == 1 && size == 20 ? "" : $"?Page={number}&PageSize={size}";

        // Act
        using var response = await client.GetAsync("/api/game-systems" + query);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string[] keys = ["hasNextPage", "hasPreviousPage", "items", "page", "pageSize", "totalCount", "totalPages"];
        Assert.Equal(keys,
            json.RootElement.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        var page = await response.Content.ReadFromJsonAsync<PagedResponse<GameSystemResponse>>();
        Assert.NotNull(page);
        Assert.Equal(number, page.Page);
        Assert.Equal(size, page.PageSize);
        Assert.Equal(itemCount, page.Items.Count);
        Assert.Equal(101, page.TotalCount);
        Assert.Equal((101 + size - 1) / size, page.TotalPages);
        Assert.Equal(number < page.TotalPages, page.HasNextPage);
        Assert.Equal(number > 1, page.HasPreviousPage);
    }

    [Fact]
    public async Task Query_OnNoMatches_ReturnsEmptyPageWithoutNotFound()
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems?Page=2");

        // Assert
        Assert.NotNull(page);
        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
        Assert.Equal(0, page.TotalPages);
        Assert.True(page.HasPreviousPage);
        Assert.False(page.HasNextPage);
    }

    [Theory]
    [InlineData("Active", 1, "match active")]
    [InlineData("Deleted", 1, "match deleted")]
    [InlineData("All", 2, "match active")]
    public async Task Query_OnStateSelection_FiltersBeforeCountingAndPaging(string state, int total, string expectedName)
    {
        var rows = await SeedAsync(["match active", "match deleted", "other deleted"]);
        await using (var arrange = Environment.CreateDbContext())
        {
            var deleted = await arrange.GameSystems.Where(x => x.Id != rows[0].Id).ToListAsync();
            foreach (var entity in deleted)
                entity.DeletedAt = DateTime.UnixEpoch;
            await arrange.SaveChangesAsync();
        }
        using var client = await Environment.CreateAuthenticatedClientAsync(state == "Active" ? "User" : "Moderator");
        var path = $"/api/game-systems?State={state}&Name=match&PageSize=1";

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(total, json.RootElement.GetProperty("totalCount").GetInt32());
        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(expectedName, item.GetProperty("name").GetString());
        switch (state)
        {
            case "Active":
                Assert.False(item.TryGetProperty("deleted_at", out _));
                break;
            case "Deleted":
                Assert.Equal(DateTime.UnixEpoch, item.GetProperty("deleted_at").GetDateTime());
                break;
            default:
                Assert.Equal(JsonValueKind.Null, item.GetProperty("deleted_at").ValueKind);
                break;
        }
    }

    [Theory]
    [InlineData("Deleted")]
    [InlineData("All")]
    public async Task Query_OnOrdinaryUserRecoveryQuery_DeniesBeforeCatalogReads(string state)
    {
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        int catalogReads = 0;
        _probe.BeforeRead = sql =>
        {
            if (sql.Contains("\"GameSystems\"", StringComparison.Ordinal))
                Interlocked.Increment(ref catalogReads);
            return Task.CompletedTask;
        };

        using var response = await client.GetAsync($"/api/game-systems?State={state}");

        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal(0, catalogReads);
    }

    [Theory]
    [InlineData("Page=no", true)]
    [InlineData("Page=0", true)]
    [InlineData("Page=-1", true)]
    [InlineData("PageSize=0", true)]
    [InlineData("PageSize=101", true)]
    [InlineData("Page=2147483647&PageSize=100", false)]
    [InlineData("SortBy=description", false)]
    [InlineData("SortBy=%20Name%20", false)]
    [InlineData("Name=%00", true)]
    [InlineData("SortBy=%00", true)]
    [InlineData("SortDirection=99&SortBy=", true)]
    [InlineData("SortDirection=sideways", true)]
    [InlineData("State=99", true)]
    [InlineData("State=unknown", true)]
    public async Task Query_OnInvalidQuery_ReturnsProblemAndValidatesUnsafeInputsBeforeReads(string query, bool beforeReads)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        int catalogReads = 0;
        _probe.BeforeRead = sql =>
        {
            if (sql.Contains("\"GameSystems\"", StringComparison.Ordinal))
                Interlocked.Increment(ref catalogReads);
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.GetAsync("/api/game-systems?" + query);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        if (beforeReads)
            Assert.Equal(0, catalogReads);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.GameSystems.AsNoTracking().ToListAsync());
    }

    private async Task<List<GameSystem>> SeedAsync(string[] names)
    {
        await using var db = Environment.CreateDbContext();
        var time = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        db.GameSystems.AddRange(names.Select((name, index) => new GameSystem
        {
            Id = Guid.Parse($"00000000-0000-0000-0000-{index + 1:D12}"),
            Name = name,
            Description = "description-only",
            CreatedAt = time.AddDays(Math.Floor(index / 2d))
        }));
        await db.SaveChangesAsync();
        return await db.GameSystems.AsNoTracking().ToListAsync();
    }
}
