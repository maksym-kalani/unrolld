using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Game;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Games;

public sealed class ManagementTests : IntegrationTestBase
{
    [Theory]
    [InlineData("Admin")]
    [InlineData("Moderator")]
    public async Task Create_OnStaffRequest_PersistsDuplicateNamesAndResolvesLocation(string role)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync(role);
        var request = new { Name = "  published edition  ", CoverImageUrl = "legacy-reference" };

        // Act
        using var first = await client.PostAsJsonAsync("/api/games", request);
        using var second = await client.PostAsJsonAsync("/api/games", request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.DoesNotContain("CoverImageUrl", await first.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        var created = await first.Content.ReadFromJsonAsync<GameResponse>();
        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.NotNull(first.Headers.Location);
        Assert.Equal($"/api/games/{created.Id}", new Uri(client.BaseAddress!, first.Headers.Location).AbsolutePath);
        using var get = await client.GetAsync(first.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var fetched = await get.Content.ReadFromJsonAsync<GameResponse>();
        Assert.NotNull(fetched);
        Assert.Equal(created.Id, fetched.Id);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Games.AsNoTracking().ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.Empty(await db.StoredFiles.AsNoTracking().ToListAsync());
        Assert.All(stored, item =>
        {
            Assert.Equal(request.Name, item.Name);
            Assert.Null(item.Description);
            Assert.Equal(DateTimeKind.Utc, item.CreatedAt.Kind);
        });
    }

    [Fact]
    public async Task Read_OnFormerCatalogRoute_ReturnsNotFound()
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        using var response = await client.GetAsync("/api/game-systems");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_OnOmittedOptionals_PersistsNulls()
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var request = new { Name = "only required field" };

        // Act
        using var response = await client.PostAsJsonAsync("/api/games", request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Games.AsNoTracking().SingleAsync();
        Assert.Equal(request.Name, stored.Name);
        Assert.Null(stored.Description);
    }

    [Theory]
    [InlineData("Admin", false)]
    [InlineData("Moderator", false)]
    [InlineData("Admin", true)]
    [InlineData("Moderator", true)]
    public async Task Update_OnReplacement_ClearsOptionalFieldsAndPreservesIdentity(string role, bool explicitNull)
    {
        // Arrange
        var original = await SeedAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync(role);
        var request = new UpdateGameRequest { Name = "replacement" };
        using var other = await client.PostAsJsonAsync("/api/games",
            new CreateGameRequest { Name = request.Name });
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);

        // Act
        using var response = explicitNull
            ? await client.PutAsJsonAsync($"/api/games/{original.Id}", request)
            : await client.PutAsJsonAsync($"/api/games/{original.Id}", new { request.Name });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Games.AsNoTracking().SingleAsync(x => x.Id == original.Id);
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
        Assert.Equal(request.Name, stored.Name);
        Assert.Null(stored.Description);
        Assert.Equal(2, await db.Games.CountAsync(x => x.Name == request.Name));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.Forbidden)]
    [InlineData("User", HttpStatusCode.Forbidden)]
    [InlineData("Visitor", HttpStatusCode.Forbidden)]
    public async Task Write_OnInsufficientAccess_DeniesWithoutStoredChanges(string? role, HttpStatusCode status)
    {
        // Arrange
        var original = await SeedAsync();
        using var client = await Environment.CreateRoleClientAsync(role);

        // Act
        using var create = await client.PostAsJsonAsync("/api/games", new CreateGameRequest { Name = "denied" });
        using var update = await client.PutAsJsonAsync($"/api/games/{original.Id}", new UpdateGameRequest { Name = "denied" });
        using var delete = await client.DeleteAsync($"/api/games/{original.Id}");

        // Assert
        await HttpAssert.ProblemAsync(create, status);
        await HttpAssert.ProblemAsync(update, status);
        await HttpAssert.ProblemAsync(delete, status);
        await AssertOriginalAsync(original);
        if (role == "User")
        {
            using var read = await client.GetAsync($"/api/games/{original.Id}");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        }
    }

    [Fact]
    public async Task Delete_OnOrdinaryUser_DeniesAndRetainsReadAccess()
    {
        // Arrange
        var original = await SeedAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        using var response = await client.DeleteAsync($"/api/games/{original.Id}");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        await AssertOriginalAsync(original);
        using var read = await client.GetAsync($"/api/games/{original.Id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Moderator")]
    public async Task Delete_OnStaff_HidesAndRetainsRecord(string role)
    {
        // Arrange
        var original = await SeedAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync(role);

        // Act
        using var response = await client.DeleteAsync($"/api/games/{original.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        using var detail = await client.GetAsync($"/api/games/{original.Id}");
        using var repeated = await client.DeleteAsync($"/api/games/{original.Id}");
        using var update = await client.PutAsJsonAsync($"/api/games/{original.Id}", new UpdateGameRequest { Name = "missing" });
        await HttpAssert.ProblemAsync(detail, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(repeated, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(update, HttpStatusCode.NotFound);
        var list = await client.GetFromJsonAsync<PagedResponse<GameResponse>>("/api/games");
        Assert.NotNull(list);
        Assert.Empty(list.Items);
        Assert.Equal(0, list.TotalCount);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Games.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.Name, stored.Name);
        Assert.Equal(original.Description, stored.Description);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
        Assert.NotNull(stored.DeletedAt);
        Assert.Equal(DateTimeKind.Utc, stored.DeletedAt.Value.Kind);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Moderator")]
    public async Task Restore_OnDeletedRecord_ReturnsSameRecordToDiscovery(string role)
    {
        var original = await SeedAsync(DateTime.UnixEpoch);
        using var client = await Environment.CreateAuthenticatedClientAsync(role);

        using var response = await client.PostAsync($"/api/games/{original.Id}/restore", null);
        using var repeated = await client.PostAsync($"/api/games/{original.Id}/restore", null);
        var detail = await client.GetFromJsonAsync<GameResponse>($"/api/games/{original.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await HttpAssert.ProblemAsync(repeated, HttpStatusCode.NotFound);
        Assert.NotNull(detail);
        Assert.Equal(original.Id, detail.Id);
        await AssertOriginalAsync(original);
    }

    [Fact]
    public async Task Restore_OnOrdinaryUser_DeniesAndRetainsDeletedRecord()
    {
        var original = await SeedAsync(DateTime.UnixEpoch);
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        using var response = await client.PostAsync($"/api/games/{original.Id}/restore", null);

        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Games.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.DeletedAt, stored.DeletedAt);
    }

    public static TheoryData<string, int, bool> FieldCases => new()
    {
        { "Name", 0, false }, { "Name", 200, true }, { "Name", 201, false },
        { "Description", 2000, true }, { "Description", 5000, true }, { "Description", 5001, false },
        { "Name", -2, false }, { "Name", -3, false }
    };

    [Theory]
    [MemberData(nameof(FieldCases))]
    public async Task Write_OnFieldBoundary_ValidatesBeforePersistence(string field, int length, bool accepted)
    {
        // Arrange
        var original = await SeedAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        string value = length switch { -1 => "bad\0text", -2 => "   ", -3 => null!, _ => new string('x', length) };
        var request = new CreateGameRequest
        {
            Name = field == "Name" ? value : "valid",
            Description = field == "Description" ? value : null,
        };

        // Act
        using var create = await client.PostAsJsonAsync("/api/games", request);
        using var update = await client.PutAsJsonAsync($"/api/games/{original.Id}", new UpdateGameRequest
        {
            Name = request.Name,
            Description = request.Description,
        });

        // Assert
        if (!accepted)
        {
            await HttpAssert.ProblemAsync(create, HttpStatusCode.BadRequest);
            await HttpAssert.ProblemAsync(update, HttpStatusCode.BadRequest);
            await AssertOriginalAsync(original);
            return;
        }
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        await using var db = Environment.CreateDbContext();
        var rows = await db.Games.AsNoTracking().ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, item =>
        {
            Assert.Equal(request.Name, item.Name);
            Assert.Equal(request.Description, item.Description);
        });
    }

    [Fact]
    public async Task Update_OnStaleCopy_ReplacesWithoutVersionPrecondition()
    {
        // Arrange
        var original = await SeedAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var first = await client.PutAsJsonAsync($"/api/games/{original.Id}",
            new UpdateGameRequest { Name = "newer", Description = "newer" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // Act
        using var stale = await client.PutAsJsonAsync($"/api/games/{original.Id}",
            new UpdateGameRequest { Name = original.Name, Description = original.Description });

        // Assert
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Games.AsNoTracking().SingleAsync();
        Assert.Equal(original.Name, stored.Name);
        Assert.Equal(original.Description, stored.Description);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
    }

    private async Task<Game> SeedAsync(DateTime? deletedAt = null)
    {
        await using var db = Environment.CreateDbContext();
        var entity = new Game
        {
            Id = Guid.NewGuid(),
            Name = "original",
            Description = "retained",
            CreatedAt = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            DeletedAt = deletedAt,
        };
        db.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    private async Task AssertOriginalAsync(Game original)
    {
        await using var db = Environment.CreateDbContext();
        var stored = await db.Games.AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.Name, stored.Name);
        Assert.Equal(original.Description, stored.Description);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
        Assert.Null(stored.DeletedAt);
    }
}
