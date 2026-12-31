using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Common;

public sealed class EntityIdentifierTests : IntegrationTestBase
{
    [Fact]
    public async Task Create_OnUnassignedKeys_GeneratesNumericIdentityAndRelatedKeysWithoutChangingRandomValues()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await using var scope = Environment.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<long>>>();
        var user = await users.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture));
        Assert.NotNull(user);
        var stamp = user.SecurityStamp;
        var role = new IdentityRole<long>("GeneratedRole");
        Assert.Equal(0L, role.Id);
        Assert.True((await roles.CreateAsync(role)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, role.Name!)).Succeeded);
        var userClaim = new Claim("test-user", "value");
        var roleClaim = new Claim("test-role", "value");
        Assert.True((await users.AddClaimAsync(user, userClaim)).Succeeded);
        Assert.True((await roles.AddClaimAsync(role, roleClaim)).Succeeded);
        var game = new Game
        {
            Name = "Generated graph",
            CreatedAt = DateTime.UtcNow,
            Links = [new() { Name = "Rules", Url = "https://example.test/rules" }],
            Tags = [new() { Value = "Generated" }],
        };
        var blobKey = Guid.NewGuid();
        var file = new StoredFile
        {
            Kind = StoredFileKind.Picture,
            UploaderId = actor.Id,
            BlobKey = blobKey,
            FileName = "picture.png",
            MediaType = "image/png",
            Size = 42,
            CreatedAt = DateTime.UtcNow,
        };
        Assert.Equal(0L, game.Id);
        Assert.Equal(0L, Assert.Single(game.Links).Id);
        Assert.Equal(0L, file.Id);
        await using var db = Environment.CreateDbContext();
        db.Games.Add(game);
        db.StoredFiles.Add(file);

        // Act
        await db.SaveChangesAsync();
        using var response = await client.GetAsync($"/api/games/{game.Id}");
        using var profile = await client.GetAsync($"/api/users/{actor.Id}");

        // Assert
        Assert.InRange(actor.Id, 1, long.MaxValue);
        Assert.InRange(role.Id, 1, long.MaxValue);
        Assert.InRange(game.Id, 1, long.MaxValue);
        Assert.InRange(file.Id, 1, long.MaxValue);
        var link = await db.GameLinks.AsNoTracking().SingleAsync(item => item.GameId == game.Id);
        Assert.InRange(link.Id, 1, long.MaxValue);
        Assert.Equal(game.Id, link.GameId);
        Assert.InRange((await db.GameTags.AsNoTracking().SingleAsync(item => item.GameId == game.Id)).Id, 1, long.MaxValue);
        Assert.InRange((await db.UserClaims.AsNoTracking().SingleAsync(item => item.UserId == actor.Id)).Id, 1, long.MaxValue);
        Assert.InRange((await db.RoleClaims.AsNoTracking().SingleAsync(item => item.RoleId == role.Id)).Id, 1, long.MaxValue);
        Assert.True(await db.UserRoles.AnyAsync(item => item.UserId == actor.Id && item.RoleId == role.Id));
        Assert.Equal(blobKey, (await db.StoredFiles.AsNoTracking().SingleAsync(item => item.Id == file.Id)).BlobKey);
        Assert.NotNull(stamp);
        Assert.Matches("^[A-Z2-7]{32}$", stamp);
        Assert.Equal(stamp, (await db.Users.AsNoTracking().SingleAsync(item => item.Id == actor.Id)).SecurityStamp);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        using var profileJson = JsonDocument.Parse(await profile.Content.ReadAsStringAsync());
        Assert.Equal(game.Id, json.RootElement.GetProperty("id").GetInt64());
        Assert.Equal(actor.Id, profileJson.RootElement.GetProperty("id").GetInt64());
        Assert.False(json.RootElement.TryGetProperty("blobKey", out _));
        Assert.True((await users.RemoveClaimAsync(user, userClaim)).Succeeded);
        Assert.True((await roles.RemoveClaimAsync(role, roleClaim)).Succeeded);
        Assert.False(await db.UserClaims.AnyAsync(item => item.UserId == actor.Id));
        Assert.False(await db.RoleClaims.AnyAsync(item => item.RoleId == role.Id));

        // Act & Assert
        db.Games.Add(new Game { Id = long.MaxValue, Name = "Assigned key", CreatedAt = DateTime.UtcNow });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("428C9", Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }
}
