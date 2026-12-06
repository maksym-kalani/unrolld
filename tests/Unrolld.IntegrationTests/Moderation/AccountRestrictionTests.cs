using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Data.Entities;
using Unrolld.IntegrationTests.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Moderation;

public sealed class AccountRestrictionTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);

    [Fact]
    public async Task Ban_OnOverlappingFifthPasswordFailure_PreservesBothIndependentRestrictions()
    {
        // Arrange
        var target = await Environment.CreateActorAsync(AppRoles.User);
        using var staff = await Environment.CreateAuthenticatedClientAsync(AppRoles.Moderator);
        using var anonymous = Environment.CreateClient();
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.AccessFailedCount = 4;
            await arrange.SaveChangesAsync();
        }
        var gate = new AsyncGate(2);
        var failureGate = new AsyncGate();
        int arrivals = 0;
        _save.BeforeSave = async db =>
        {
            var entry = db.ChangeTracker.Entries<AppUser>().FirstOrDefault(x => x.Entity.Id == target.Id
                && x.State == EntityState.Modified);
            if (entry is null || Interlocked.Increment(ref arrivals) > 2)
                return;
            bool failedPassword = entry.Entity.AccessFailedCount == 0;
            await gate.EnterAsync();
            if (failedPassword)
                await failureGate.EnterAsync();
        };

        // Act
        var banning = staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "overlap" });
        var failing = anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = target.UserName,
            Password = AccountAccessTests.Password("minimum")
        });
        try
        {
            await gate.Arrived;
            Assert.False(banning.IsCompleted);
            Assert.False(failing.IsCompleted);
            gate.Release();
            await failureGate.Arrived;
            using var ban = await banning;
            Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
            Assert.False(failing.IsCompleted);
        }
        finally
        {
            gate.Release();
            failureGate.Release();
        }
        using var failure = await failing;

        // Assert
        await HttpAssert.ProblemAsync(failure, HttpStatusCode.Unauthorized);
        Assert.True(arrivals >= 2);
        await using var baseline = Environment.CreateDbContext();
        var locked = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(0, locked.AccessFailedCount);
        Assert.InRange(locked.LockoutEnd!.Value, DateTimeOffset.UtcNow.AddMinutes(14), DateTimeOffset.UtcNow.AddMinutes(16));
        Assert.Single(await baseline.UserBans.AsNoTracking().Where(x => x.UserId == target.Id && x.UnbannedAt == null).ToListAsync());
        using var lift = await staff.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = target.Id });
        Assert.Equal(HttpStatusCode.NoContent, lift.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(locked.LockoutEnd, (await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id)).LockoutEnd);
    }

    [Fact]
    public async Task Ban_OnOverlappingReplacements_CommitsExactlyOneActiveBan()
    {
        // Arrange
        var target = await Environment.CreateActorAsync(AppRoles.User);
        var actor = await Environment.CreateActorAsync(AppRoles.Moderator);
        var auth = await Environment.LoginAsync(actor);
        using var leftClient = Environment.CreateBearerClient(auth);
        using var rightClient = Environment.CreateBearerClient(auth);
        var gate = new AsyncGate(2);
        int arrivals = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == target.Id
            && x.State == EntityState.Modified) && Interlocked.Increment(ref arrivals) <= 2
            ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var left = leftClient.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "left" });
        var right = rightClient.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "right" });
        try
        {
            await gate.Arrived;
            Assert.False(left.IsCompleted);
            Assert.False(right.IsCompleted);
        }
        finally
        {
            gate.Release();
        }
        using var first = await left;
        using var second = await right;

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        Assert.True(arrivals >= 2);
        await using var db = Environment.CreateDbContext();
        var bans = await db.UserBans.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync();
        Assert.Equal(2, bans.Count);
        Assert.Single(bans, x => x.UnbannedAt == null);
        Assert.Single(bans, x => x.UnbannedAt != null);
    }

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
