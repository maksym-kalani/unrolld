using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.IntegrationTests.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Moderation;

public sealed class AccountRestrictionTests : IntegrationTestBase
{
    [Fact]
    public async Task BanAndLift_OnIndependentFailedPasswordLockout_PreservesItsEnd()
    {
        // Arrange
        var target = await Environment.CreateActorAsync(AppRoles.User);
        using var staff = await Environment.CreateAuthenticatedClientAsync(AppRoles.Moderator);
        using var anonymous = Environment.CreateClient();
        for (int attempt = 0; attempt < 5; attempt++)
        {
            using var failure = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                UserName = target.UserName,
                Password = AccountAccessTests.Password("minimum")
            });
            Assert.Equal(HttpStatusCode.Unauthorized, failure.StatusCode);
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.True(before.LockoutEnd > DateTimeOffset.UtcNow);

        // Act
        using var ban = await staff.PostAsJsonAsync("/api/bans", new BanUserRequest
        {
            UserId = target.Id,
            Reason = "independent moderation"
        });
        using var lift = await staff.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = target.Id });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, lift.StatusCode);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(0, after.AccessFailedCount);
        Assert.NotNull((await db.UserBans.AsNoTracking().SingleAsync()).UnbannedAt);
    }
}
