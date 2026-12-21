using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class ManagementTests : IntegrationTestBase
{
    [Theory]
    [InlineData("Admin")]
    [InlineData("Moderator")]
    public async Task Create_OnStaffRequest_PersistsDuplicateNamesAndResolvesLocation(string role)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync(role);
        var request = new CreateGameSystemRequest { Name = "  published edition  ", CoverImageUrl = "not an address" };

        // Act
        using var first = await client.PostAsJsonAsync("/api/game-systems", request);
        using var second = await client.PostAsJsonAsync("/api/game-systems", request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var created = await first.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.NotNull(first.Headers.Location);
        using var get = await client.GetAsync(first.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var fetched = await get.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(fetched);
        Assert.Equal(created.Id, fetched.Id);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.AsNoTracking().ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(stored, item =>
        {
            Assert.Equal(request.Name, item.Name);
            Assert.Null(item.Description);
            Assert.Equal(request.CoverImageUrl, item.CoverImageUrl);
            Assert.Equal(DateTimeKind.Utc, item.CreatedAt.Kind);
        });
    }

    [Fact]
    public async Task Create_OnOmittedOptionals_PersistsNulls()
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var request = new { Name = "only required field" };

        // Act
        using var response = await client.PostAsJsonAsync("/api/game-systems", request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.AsNoTracking().SingleAsync();
        Assert.Equal(request.Name, stored.Name);
        Assert.Null(stored.Description);
        Assert.Null(stored.CoverImageUrl);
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
        var request = new UpdateGameSystemRequest { Name = "replacement" };
        using var other = await client.PostAsJsonAsync("/api/game-systems",
            new CreateGameSystemRequest { Name = request.Name });
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);

        // Act
        using var response = explicitNull
            ? await client.PutAsJsonAsync($"/api/game-systems/{original.Id}", request)
            : await client.PutAsJsonAsync($"/api/game-systems/{original.Id}", new { request.Name });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.AsNoTracking().SingleAsync(x => x.Id == original.Id);
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
        Assert.Equal(request.Name, stored.Name);
        Assert.Null(stored.Description);
        Assert.Null(stored.CoverImageUrl);
        Assert.Equal(2, await db.GameSystems.CountAsync(x => x.Name == request.Name));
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
        using var create = await client.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "denied" });
        using var update = await client.PutAsJsonAsync($"/api/game-systems/{original.Id}", new UpdateGameSystemRequest { Name = "denied" });
        using var delete = await client.DeleteAsync($"/api/game-systems/{original.Id}");

        // Assert
        await HttpAssert.ProblemAsync(create, status);
        await HttpAssert.ProblemAsync(update, status);
        await HttpAssert.ProblemAsync(delete, status);
        await AssertOriginalAsync(original);
        if (role == "User")
        {
            using var read = await client.GetAsync($"/api/game-systems/{original.Id}");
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
        using var response = await client.DeleteAsync($"/api/game-systems/{original.Id}");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        await AssertOriginalAsync(original);
        using var read = await client.GetAsync($"/api/game-systems/{original.Id}");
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
        using var response = await client.DeleteAsync($"/api/game-systems/{original.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        using var detail = await client.GetAsync($"/api/game-systems/{original.Id}");
        using var repeated = await client.DeleteAsync($"/api/game-systems/{original.Id}");
        using var update = await client.PutAsJsonAsync($"/api/game-systems/{original.Id}", new UpdateGameSystemRequest { Name = "missing" });
        await HttpAssert.ProblemAsync(detail, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(repeated, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(update, HttpStatusCode.NotFound);
        var list = await client.GetFromJsonAsync<PagedResponse<GameSystemResponse>>("/api/game-systems");
        Assert.NotNull(list);
        Assert.Empty(list.Items);
        Assert.Equal(0, list.TotalCount);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.Name, stored.Name);
        Assert.Equal(original.Description, stored.Description);
        Assert.Equal(original.CoverImageUrl, stored.CoverImageUrl);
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

        using var response = await client.PostAsync($"/api/game-systems/{original.Id}/restore", null);
        using var repeated = await client.PostAsync($"/api/game-systems/{original.Id}/restore", null);
        var detail = await client.GetFromJsonAsync<GameSystemResponse>($"/api/game-systems/{original.Id}");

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

        using var response = await client.PostAsync($"/api/game-systems/{original.Id}/restore", null);

        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.DeletedAt, stored.DeletedAt);
    }

    public static TheoryData<string, int, bool> FieldCases => new()
    {
        { "Name", 0, false }, { "Name", 200, true }, { "Name", 201, false },
        { "Description", 2000, true }, { "Description", 2001, false },
        { "CoverImageUrl", 500, true }, { "CoverImageUrl", 501, false },
        { "Name", -1, false }, { "Description", -1, false }, { "CoverImageUrl", -1, false },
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
        var request = new CreateGameSystemRequest
        {
            Name = field == "Name" ? value : "valid",
            Description = field == "Description" ? value : null,
            CoverImageUrl = field == "CoverImageUrl" ? value : null
        };

        // Act
        using var create = await client.PostAsJsonAsync("/api/game-systems", request);
        using var update = await client.PutAsJsonAsync($"/api/game-systems/{original.Id}", new UpdateGameSystemRequest
        {
            Name = request.Name,
            Description = request.Description,
            CoverImageUrl = request.CoverImageUrl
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
        var rows = await db.GameSystems.AsNoTracking().ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, item =>
        {
            Assert.Equal(request.Name, item.Name);
            Assert.Equal(request.Description, item.Description);
            Assert.Equal(request.CoverImageUrl, item.CoverImageUrl);
        });
    }

    [Fact]
    public async Task Update_OnStaleCopy_ReplacesWithoutVersionPrecondition()
    {
        // Arrange
        var original = await SeedAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var first = await client.PutAsJsonAsync($"/api/game-systems/{original.Id}",
            new UpdateGameSystemRequest { Name = "newer", Description = "newer" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // Act
        using var stale = await client.PutAsJsonAsync($"/api/game-systems/{original.Id}",
            new UpdateGameSystemRequest { Name = original.Name, Description = original.Description });

        // Assert
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.AsNoTracking().SingleAsync();
        Assert.Equal(original.Name, stored.Name);
        Assert.Equal(original.Description, stored.Description);
        Assert.Null(stored.CoverImageUrl);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
    }

    private async Task<GameSystem> SeedAsync(DateTime? deletedAt = null)
    {
        await using var db = Environment.CreateDbContext();
        var entity = new GameSystem
        {
            Id = Guid.NewGuid(),
            Name = "original",
            Description = "retained",
            CoverImageUrl = "old",
            CreatedAt = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            DeletedAt = deletedAt,
        };
        db.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    private async Task AssertOriginalAsync(GameSystem original)
    {
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystems.AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.Name, stored.Name);
        Assert.Equal(original.Description, stored.Description);
        Assert.Equal(original.CoverImageUrl, stored.CoverImageUrl);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
        Assert.Null(stored.DeletedAt);
    }
}
