using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class MissingAccountTests : IntegrationTestBase
{
    [Fact]
    public async Task Get_OnRealTokenWhoseAccountIsMissing_RejectsAcrossProtectedRoutes()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("Admin");
        var target = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture));
            Assert.NotNull(user);
            Assert.True((await manager.DeleteAsync(user)).Succeeded);
        });

        // Act
        using var history = await client.GetAsync("/api/bans");
        using var ban = await client.PostAsJsonAsync("/api/bans", new Unrolld.Business.Models.Bans.BanUserRequest { UserId = target.Id, Reason = "denied" });
        using var lift = await client.PostAsJsonAsync("/api/bans/unban", new Unrolld.Business.Models.Bans.UnbanUserRequest { UserId = target.Id });

        // Assert
        await HttpAssert.ProblemAsync(history, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(ban, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(lift, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.UserBans.AsNoTracking().ToListAsync());
        Assert.Null((await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id)).LockoutEnd);
    }
}
