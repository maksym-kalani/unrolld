using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class UpdateGameSystemTests : IntegrationTestBase
{
    [Fact]
    public async Task Update_OnValidModeratorRequest_UpdatesStoredGameSystem()
    {
        // Arrange
        var original = new GameSystem
        {
            Id = Guid.NewGuid(),
            Name = "Original name",
            Description = "Original description",
            CoverImageUrl = "https://example.test/original.png",
            CreatedAt = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc)
        };
        await using (var db = Environment.CreateDbContext())
        {
            db.GameSystems.Add(original);
            await db.SaveChangesAsync();
        }

        using var client = await Environment.CreateAuthenticatedClientAsync(role: "Moderator");
        var request = new UpdateGameSystemRequest
        {
            Name = "Updated name",
            Description = "Updated description",
            CoverImageUrl = null
        };

        // Act
        using var response = await client.PutAsJsonAsync($"/api/game-systems/{original.Id}", request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(updated);
        Assert.Equal(original.Id, updated.Id);
        Assert.Equal(request.Name, updated.Name);
        Assert.Equal(request.Description, updated.Description);
        Assert.Null(updated.CoverImageUrl);
        Assert.Equal(original.CreatedAt, updated.CreatedAt);

        await using var verificationDb = Environment.CreateDbContext();
        var stored = await verificationDb.GameSystems.AsNoTracking().SingleAsync(x => x.Id == original.Id);
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(request.Name, stored.Name);
        Assert.Equal(request.Description, stored.Description);
        Assert.Null(stored.CoverImageUrl);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
    }
}
