using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class PasswordConcurrencyTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();
    private readonly QueryProbe _query = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_query);
    }

    [Theory]
    [InlineData("ban")]
    [InlineData("deletion")]
    public async Task ForgotPassword_OnOverlappingRestriction_DoesNotNotifyFromStaleEligibility(string restriction)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var admin = await Environment.CreateActorAsync("Admin");
        using var staff = Environment.CreateBearerClient(await Environment.LoginAsync(admin));
        using var anonymous = Environment.CreateClient();
        var recoveryGate = new AsyncGate();
        var restrictionGate = new AsyncGate();
        int recoveryArrivals = 0;
        int restrictionArrivals = 0;
        _query.BeforeRead = async sql =>
        {
            if (sql.Contains("FROM \"UserBans\"", StringComparison.Ordinal) && Interlocked.Increment(ref recoveryArrivals) == 1)
                await recoveryGate.EnterAsync();
        };
        _save.BeforeSave = async db =>
        {
            if (db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id
                && x.State is EntityState.Modified or EntityState.Deleted)
                && Interlocked.Increment(ref restrictionArrivals) == 1)
                await restrictionGate.EnterAsync();
        };

        // Act
        var recoveryTask = anonymous.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = actor.Email });
        await recoveryGate.Arrived;
        var restrictionTask = restriction == "ban"
            ? staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = actor.Id, Reason = "overlapping recovery" })
            : staff.DeleteAsync("/api/users/" + actor.Id);
        try
        {
            await restrictionGate.Arrived;
            restrictionGate.Release();
            using var restricted = await restrictionTask.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(HttpStatusCode.NoContent, restricted.StatusCode);
        }
        finally
        {
            restrictionGate.Release();
            recoveryGate.Release();
        }
        using var response = await recoveryTask.WaitAsync(TimeSpan.FromSeconds(15));
        _query.BeforeRead = null;
        _save.BeforeSave = null;

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(recoveryArrivals >= 1);
        Assert.True(restrictionArrivals >= 1);
        Assert.DoesNotContain(Environment.Logs.Entries, x => x.Category.EndsWith("ConsoleNotificationService", StringComparison.Ordinal));
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actor.Id);
        if (restriction == "deletion")
        {
            Assert.Null(after);
            Assert.Empty(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        }
        else
        {
            Assert.NotNull(after);
            Assert.Null(after.DeletedAt);
            Assert.Null(after.LockoutEnd);
        }
        Assert.Equal(restriction == "ban" ? 1 : 0, await db.UserBans.CountAsync(x => x.UserId == actor.Id));
    }

    [Theory]
    [InlineData("login", "change")]
    [InlineData("login", "reset")]
    [InlineData("refresh", "change")]
    [InlineData("refresh", "reset")]
    public async Task Issue_OnOverlappingPasswordTermination_RejectsOriginalProofOnRetry(
        string issuance, string termination)
    {
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        var original = await Environment.LoginAsync(actor);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var overlap = new SaveOverlap(actor.Id);
        _save.BeforeSave = overlap.BeforeSaveAsync;
        using var anonymous = Environment.CreateClient();
        using var caller = Environment.CreateBearerClient(original);

        var pending = issuance == "login"
            ? anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                UserName = actor.UserName,
                Password = actor.Password
            })
            : anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest
            {
                RefreshToken = original.RefreshToken
            });
        try
        {
            await overlap.FirstArrived;
            var terminating = termination == "change"
                ? caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
                {
                    CurrentPassword = actor.Password,
                    NewPassword = actor.Password
                })
                : anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
                {
                    Email = actor.Email,
                    Token = proof,
                    NewPassword = actor.Password
                });
            await overlap.SecondArrived;
            Assert.False(pending.IsCompleted);
            using var terminated = await terminating.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(termination == "change" ? HttpStatusCode.NoContent : HttpStatusCode.OK,
                terminated.StatusCode);
            Assert.False(pending.IsCompleted);
        }
        finally
        {
            overlap.Release();
        }
        using var result = await pending.WaitAsync(TimeSpan.FromSeconds(15));
        _save.BeforeSave = null;

        Assert.Equal(2, overlap.Participants);
        await HttpAssert.ProblemAsync(result, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.SecurityStamp != after.SecurityStamp);
        Assert.NotEqual(before.WriteRevision, after.WriteRevision);
        Assert.Equal(0, after.AccessFailedCount);
        Assert.Null(after.LockoutEnd);
        var credential = Assert.Single(await db.RefreshTokens.AsNoTracking()
            .Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.NotNull(credential.RevokedAt);
        Assert.Equal(RevokeReason.SecurityRevocation, credential.RevokeReason);
        using var read = await caller.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(read, HttpStatusCode.Unauthorized);
        using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest
        {
            RefreshToken = original.RefreshToken
        });
        await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        var fresh = await Environment.LoginAsync(actor);
        using var bearer = Environment.CreateBearerClient(fresh);
        using var freshRead = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, freshRead.StatusCode);
    }

    [Theory]
    [InlineData("reset")]
    [InlineData("change")]
    public async Task PasswordOperation_OnExhaustedIdentityConflicts_ReturnsSafeConflictAfterTwelveAttempts(string operation)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        int conflicts = 0;
        _save.BeforeSave = async db =>
        {
            if (!db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id
                && x.State == EntityState.Modified && x.Entity.PasswordHash != before.PasswordHash))
                return;
            Interlocked.Increment(ref conflicts);
            await Environment.WithIdentityAsync(async manager =>
            {
                var user = await manager.FindByIdAsync(actor.Id);
                Assert.NotNull(user);
                user.AccessFailedCount++;
                Assert.True((await manager.UpdateAsync(user)).Succeeded);
            });
        };
        using var anonymous = Environment.CreateClient();
        using var caller = Environment.CreateBearerClient(auth);

        // Act
        using var response = operation == "reset"
            ? await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = actor.Email,
                Token = proof,
                NewPassword = AccountAccessTests.Password("minimum")
            })
            : await caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
            {
                CurrentPassword = actor.Password,
                NewPassword = AccountAccessTests.Password("minimum")
            });
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(12, conflicts);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(12, after.AccessFailedCount);
        Assert.Null(after.LockoutEnd);
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }

    [Fact]
    public async Task ChangePassword_OnOverlappingWrongProofs_PersistsBothFailedAttempts()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var overlap = new AsyncGate(2);
        int arrivals = 0;
        _save.BeforeSave = async db =>
        {
            if (db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id
                && x.State == EntityState.Modified && x.Entity.AccessFailedCount == 1))
            {
                Interlocked.Increment(ref arrivals);
                await overlap.EnterAsync();
            }
        };
        using var first = Environment.CreateBearerClient(auth);
        using var second = Environment.CreateBearerClient(auth);
        var request = new ChangePasswordRequest
        {
            CurrentPassword = AccountAccessTests.Password("maximum"),
            NewPassword = AccountAccessTests.Password("minimum")
        };

        // Act
        var firstTask = first.PostAsJsonAsync("/api/auth/change-password", request);
        var secondTask = second.PostAsJsonAsync("/api/auth/change-password", request);
        try
        {
            await overlap.Arrived;
            Assert.Equal(2, arrivals);
        }
        finally
        {
            overlap.Release();
        }
        using var firstResponse = await firstTask.WaitAsync(TimeSpan.FromSeconds(15));
        using var secondResponse = await secondTask.WaitAsync(TimeSpan.FromSeconds(15));
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(firstResponse, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(secondResponse, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(2, after.AccessFailedCount);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Null(after.LockoutEnd);
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }

    [Theory]
    [InlineData("change")]
    [InlineData("reset")]
    public async Task PasswordOperation_OnResetKeepingSamePassword_RejectsRevokedProofOnRetry(string operation)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var changeGate = new AsyncGate();
        var resetGate = new AsyncGate();
        int arrivals = 0;
        _save.BeforeSave = async db =>
        {
            if (!db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id
                && x.State == EntityState.Modified && x.Entity.PasswordHash != before.PasswordHash))
                return;
            int arrival = Interlocked.Increment(ref arrivals);
            if (arrival == 1)
                await changeGate.EnterAsync();
            else if (arrival == 2)
                await resetGate.EnterAsync();
        };
        using var caller = Environment.CreateBearerClient(auth);
        using var anonymous = Environment.CreateClient();

        // Act
        var changeTask = operation == "change"
            ? caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
            {
                CurrentPassword = actor.Password,
                NewPassword = AccountAccessTests.Password("minimum")
            })
            : anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = actor.Email,
                Token = proof,
                NewPassword = AccountAccessTests.Password("minimum")
            });
        await changeGate.Arrived;
        var resetTask = anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = actor.Password
        });
        try
        {
            await resetGate.Arrived;
            Assert.Equal(2, arrivals);
            resetGate.Release();
            using var reset = await resetTask.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        }
        finally
        {
            resetGate.Release();
            changeGate.Release();
        }
        using var change = await changeTask.WaitAsync(TimeSpan.FromSeconds(15));
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(change, operation == "change" ? HttpStatusCode.Unauthorized : HttpStatusCode.BadRequest);
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.True(await manager.CheckPasswordAsync(user, actor.Password));
            Assert.False(await manager.CheckPasswordAsync(user, AccountAccessTests.Password("minimum")));
        });
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.SecurityStamp != after.SecurityStamp);
        Assert.NotNull((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
        using var read = await caller.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(read, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ResetPassword_OnConcurrentIdentityCounterUpdate_ReloadsAndRetriesWholeOperation()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        var resetGate = new AsyncGate();
        var counterGate = new AsyncGate();
        int resetArrivals = 0;
        int counterArrivals = 0;
        _save.BeforeSave = async db =>
        {
            var entry = db.ChangeTracker.Entries<AppUser>().SingleOrDefault(x => x.Entity.Id == actor.Id && x.State == EntityState.Modified);
            if (entry is null)
                return;
            bool reset = entry.Entity.PasswordHash != entry.OriginalValues.GetValue<string>(nameof(AppUser.PasswordHash));
            if (reset && Interlocked.Increment(ref resetArrivals) == 1)
                await resetGate.EnterAsync();
            if (!reset && entry.Entity.AccessFailedCount == 2 && Interlocked.Increment(ref counterArrivals) == 1)
                await counterGate.EnterAsync();
        };
        using var client = Environment.CreateClient();

        // Act
        var resetTask = client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = AccountAccessTests.Password("minimum")
        });
        await resetGate.Arrived;
        var counterTask = Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            user.AccessFailedCount = 2;
            Assert.True((await manager.UpdateAsync(user)).Succeeded);
        });
        try
        {
            await counterGate.Arrived;
            counterGate.Release();
            await counterTask.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            counterGate.Release();
            resetGate.Release();
        }
        using var response = await resetTask.WaitAsync(TimeSpan.FromSeconds(15));
        _save.BeforeSave = null;

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(resetArrivals >= 2);
        Assert.Equal(1, counterArrivals);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(0, after.AccessFailedCount);
        Assert.Null(after.LockoutEnd);
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.True(await manager.CheckPasswordAsync(user, AccountAccessTests.Password("minimum")));
        });
    }

    [Theory]
    [InlineData("reset", "ban")]
    [InlineData("reset", "deletion")]
    [InlineData("change", "ban")]
    [InlineData("change", "deletion")]
    public async Task PasswordOperation_OnOverlappingRestriction_UsesFreshRestrictionWithoutRestoringAccess(string operation, string restriction)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        var admin = await Environment.CreateActorAsync("Admin");
        using var staff = Environment.CreateBearerClient(await Environment.LoginAsync(admin));
        using var caller = Environment.CreateBearerClient(auth);
        using var anonymous = Environment.CreateClient();
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        if (operation == "reset")
        {
            await using var arrange = Environment.CreateDbContext();
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.AccessFailedCount = 4;
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var passwordGate = new AsyncGate();
        var restrictionGate = new AsyncGate();
        int passwordArrivals = 0;
        int restrictionArrivals = 0;
        _save.BeforeSave = async db =>
        {
            var entry = db.ChangeTracker.Entries<AppUser>().SingleOrDefault(x => x.Entity.Id == actor.Id
                && x.State is EntityState.Modified or EntityState.Deleted);
            if (entry is null)
                return;
            bool password = entry.Entity.PasswordHash is not null && entry.Entity.PasswordHash != before.PasswordHash;
            if (password && Interlocked.Increment(ref passwordArrivals) == 1)
                await passwordGate.EnterAsync();
            if (!password && Interlocked.Increment(ref restrictionArrivals) == 1)
                await restrictionGate.EnterAsync();
        };

        // Act
        var passwordTask = operation == "reset"
            ? anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = actor.Email,
                Token = proof,
                NewPassword = AccountAccessTests.Password("minimum")
            })
            : caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
            {
                CurrentPassword = actor.Password,
                NewPassword = AccountAccessTests.Password("minimum")
            });
        await passwordGate.Arrived;
        var restrictionTask = restriction == "ban"
            ? staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = actor.Id, Reason = "overlapping restriction" })
            : staff.DeleteAsync("/api/users/" + actor.Id);
        try
        {
            await restrictionGate.Arrived;
            restrictionGate.Release();
            using var restricted = await restrictionTask.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(HttpStatusCode.NoContent, restricted.StatusCode);
        }
        finally
        {
            restrictionGate.Release();
            passwordGate.Release();
        }
        using var response = await passwordTask.WaitAsync(TimeSpan.FromSeconds(15));
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(response, operation == "reset" ? HttpStatusCode.BadRequest : HttpStatusCode.Unauthorized);
        Assert.Equal(1, passwordArrivals);
        Assert.True(restrictionArrivals >= 1);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actor.Id);
        if (restriction == "deletion")
        {
            Assert.Null(after);
            Assert.Empty(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        }
        else
        {
            Assert.NotNull(after);
            Assert.Null(after.DeletedAt);
            Assert.Equal(before.LockoutEnd, after.LockoutEnd);
            Assert.True(before.PasswordHash == after.PasswordHash);
        }
        Assert.Equal(restriction == "ban" ? 1 : 0, await db.UserBans.CountAsync(x => x.UserId == actor.Id));
        Assert.All(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync(), x => Assert.NotNull(x.RevokedAt));
        using var oldRead = await caller.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(oldRead, HttpStatusCode.Unauthorized);
    }
}
