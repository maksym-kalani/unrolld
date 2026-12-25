using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Game;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Games;

public sealed class UpdateGameTests : IntegrationTestBase
{
    [Fact]
    public async Task Update_OnValidModeratorRequest_UpdatesStoredGame()
    {
        // Arrange
        var original = new Game
        {
            Id = Guid.NewGuid(),
            Name = "Original name",
            Description = "Original description",
            CreatedAt = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc)
        };
        await using (var db = Environment.CreateDbContext())
        {
            db.Games.Add(original);
            await db.SaveChangesAsync();
        }

        using var client = await Environment.CreateAuthenticatedClientAsync(role: "Moderator");
        var request = new UpdateGameRequest
        {
            Name = "Updated name",
            Description = "Updated description",
        };

        // Act
        using var response = await client.PutAsJsonAsync($"/api/games/{original.Id}", request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<GameResponse>();
        Assert.NotNull(updated);
        Assert.Equal(original.Id, updated.Id);
        Assert.Equal(request.Name, updated.Name);
        Assert.Equal(request.Description, updated.Description);
        Assert.Equal(original.CreatedAt, updated.CreatedAt);

        await using var verificationDb = Environment.CreateDbContext();
        var stored = await verificationDb.Games.AsNoTracking().SingleAsync(x => x.Id == original.Id);
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(request.Name, stored.Name);
        Assert.Equal(request.Description, stored.Description);
        Assert.Equal(original.CreatedAt, stored.CreatedAt);
    }
}
