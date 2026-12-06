using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class RestrictionTests : IntegrationTestBase
{
    [Theory]
    [InlineData("ban", "login")]
    [InlineData("ban", "refresh")]
    [InlineData("ban", "bearer")]
    [InlineData("deleted", "login")]
    [InlineData("deleted", "refresh")]
    [InlineData("deleted", "bearer")]
    [InlineData("lockout", "refresh")]
    public async Task Authenticate_OnCurrentRestriction_DeniesDespiteOtherwiseValidProof(string restriction, string operation)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateBearerClient(auth);
        using var valid = await client.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            if (restriction == "deleted")
                user.DeletedAt = DateTime.UtcNow;
            else if (restriction == "lockout")
            {
                user.LockoutEnabled = true;
                user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            }
            else
                arrange.UserBans.Add(new UserBan { Id = Guid.NewGuid(), UserId = actor.Id, BannedAt = DateTime.UtcNow, Reason = "independent-ban" });
            await arrange.SaveChangesAsync();
        }

        // Act
        using var response = operation switch
        {
            "login" => await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = actor.Password }),
            "refresh" => await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken }),
            _ => await client.GetAsync("/api/game-systems")
        };

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        var token = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        Assert.Null(token.RevokedAt);
        Assert.Null(token.RevokeReason);
    }
}
