using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class PasswordOperationAtomicityTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();
    private readonly CommitProbe _commit = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_commit);
    }

    [Theory]
    [InlineData("reset", "revocation")]
    [InlineData("reset", "lockout")]
    [InlineData("reset", "lockout-end")]
    [InlineData("reset", "commit")]
    [InlineData("reset", "post-commit")]
    [InlineData("change", "revocation")]
    [InlineData("change", "lockout")]
    [InlineData("change", "commit")]
    [InlineData("change", "post-commit")]
    public async Task PasswordOperation_OnPersistenceFault_RespectsCommitBoundary(string operation, string fault)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var first = await Environment.LoginAsync(actor);
        var second = await Environment.LoginAsync(actor);
        var other = await Environment.CreateActorAsync("User");
        var otherAuth = await Environment.LoginAsync(other);
        using var anonymous = Environment.CreateClient();
        var pairs = new[] { first, second };
        for (int i = 0; i < pairs.Length; i++)
        {
            using var bearer = Environment.CreateBearerClient(pairs[i]);
            using var read = await bearer.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = pairs[i].RefreshToken });
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
            pairs[i] = (await refresh.Content.ReadFromJsonAsync<AuthResponse>())!;
            Assert.NotNull(pairs[i]);
        }
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.AccessFailedCount = 3;
            if (operation == "reset")
                user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var credentials = await baseline.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        Assert.Equal(2, credentials.Count(x => x.RevokedAt is null));
        bool writeFaultReached = false;
        _save.BeforeSave = db =>
        {
            bool revoke = fault == "revocation" && db.ChangeTracker.Entries<RefreshToken>()
                .Any(x => x.State == EntityState.Modified && x.Entity.RevokeReason == RevokeReason.SecurityRevocation);
            bool lockout = db.ChangeTracker.Entries<AppUser>()
                .Any(x => x.State == EntityState.Modified && x.Entity.Id == actor.Id
                    && ((fault == "lockout" && x.Entity.AccessFailedCount == 0)
                        || (fault == "lockout-end" && x.Entity.LockoutEnd is null)));
            if (revoke || lockout)
            {
                writeFaultReached = true;
                throw new InvalidOperationException("injected-password-write-failure");
            }
            return Task.CompletedTask;
        };
        _commit.Fail = fault == "commit";
        _commit.FailAfterCommit = fault == "post-commit";
        string replacement = AccountAccessTests.Password("minimum");
        using var caller = Environment.CreateBearerClient(pairs[0]);

        // Act
        using var response = operation == "reset"
            ? await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = actor.Email,
                Token = proof,
                NewPassword = replacement
            })
            : await caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
            {
                CurrentPassword = actor.Password,
                NewPassword = replacement
            });
        _save.BeforeSave = null;
        _commit.Fail = false;
        _commit.FailAfterCommit = false;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal(fault is "revocation" or "lockout" or "lockout-end", writeFaultReached);
        Assert.Equal(fault is "commit" or "post-commit" ? 1 : 0, _commit.CommitFaults);
        Assert.Contains(Environment.Logs.Entries, x =>
        {
            if (x.Exception is null)
                return false;
            var exceptions = x.Exception is AggregateException aggregate
                ? aggregate.Flatten().InnerExceptions : [x.Exception];
            return exceptions.Any(exception => exception is InvalidOperationException
                && exception.Message.StartsWith("injected-", StringComparison.Ordinal));
        });
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("injected-", body, StringComparison.Ordinal);
        Assert.False(body.Contains(proof, StringComparison.Ordinal));
        Assert.False(body.Contains(actor.Password, StringComparison.Ordinal));
        await using (var db = Environment.CreateDbContext())
        {
            var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            bool committed = fault == "post-commit";
            Assert.Equal(committed, before.PasswordHash != after.PasswordHash);
            Assert.Equal(committed, before.SecurityStamp != after.SecurityStamp);
            Assert.Equal(committed ? 0 : before.AccessFailedCount, after.AccessFailedCount);
            Assert.Equal(committed ? null : before.LockoutEnd, after.LockoutEnd);
            var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
            Assert.Equal(credentials.Select(x => x.Id).Order(), tokens.Select(x => x.Id).Order());
            foreach (var token in tokens)
            {
                var original = credentials.Single(x => x.Id == token.Id);
                if (committed && original.RevokedAt is null)
                {
                    Assert.NotNull(token.RevokedAt);
                    Assert.Equal(RevokeReason.SecurityRevocation, token.RevokeReason);
                }
                else
                {
                    Assert.Equal(original.RevokedAt, token.RevokedAt);
                    Assert.Equal(original.RevokeReason, token.RevokeReason);
                }
            }
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == other.Id)).RevokedAt);
        }
        if (operation == "reset" && fault != "post-commit")
        {
            using var restricted = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest
            {
                RefreshToken = pairs[0].RefreshToken
            });
            await HttpAssert.ProblemAsync(restricted, HttpStatusCode.Unauthorized);
            await using var arrange = Environment.CreateDbContext();
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.LockoutEnd = null;
            await arrange.SaveChangesAsync();
        }
        foreach (var pair in pairs)
        {
            using var bearer = Environment.CreateBearerClient(pair);
            using var read = await bearer.GetAsync("/api/game-systems");
            Assert.Equal(fault == "post-commit" ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, read.StatusCode);
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = pair.RefreshToken });
            Assert.Equal(fault == "post-commit" ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, refresh.StatusCode);
        }
        using var otherClient = Environment.CreateBearerClient(otherAuth);
        using var otherRead = await otherClient.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, otherRead.StatusCode);
    }

    [Fact]
    public async Task ResetPassword_OnRealIdentityLockoutWriteRejection_RollsBackAllWrites()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.LockoutEnabled = false;
            user.AccessFailedCount = 3;
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = AccountAccessTests.Password("minimum")
        });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.False(after.LockoutEnabled);
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(auth.RefreshToken))).RevokedAt);
    }

    [Fact]
    public async Task ChangePassword_OnInvalidPolicyWithNonzeroCounter_DoesNotMutateBeforeFiveRealFailuresLockOut()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.AccessFailedCount = 3;
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        using var caller = Environment.CreateBearerClient(auth);

        // Act
        using var invalid = await caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
        {
            CurrentPassword = actor.Password,
            NewPassword = AccountAccessTests.Password("uppercase")
        });

        // Assert
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        await using (var db = Environment.CreateDbContext())
        {
            var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.True(before.PasswordHash == after.PasswordHash);
            Assert.True(before.SecurityStamp == after.SecurityStamp);
            Assert.Equal(3, after.AccessFailedCount);
            Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        }
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.AccessFailedCount = 0;
            await arrange.SaveChangesAsync();
        }
        var started = DateTimeOffset.UtcNow;
        for (int attempt = 1; attempt <= 5; attempt++)
        {
            using var wrong = await caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
            {
                CurrentPassword = AccountAccessTests.Password("maximum"),
                NewPassword = AccountAccessTests.Password("minimum")
            });
            await HttpAssert.ProblemAsync(wrong, HttpStatusCode.Unauthorized);
            using var failure = System.Text.Json.JsonDocument.Parse(await wrong.Content.ReadAsStringAsync());
            Assert.Equal(attempt < 5 ? StringConstants.IncorrectCurrentPassword : StringConstants.AccountLockedOut,
                failure.RootElement.GetProperty("title").GetString());
            await using var db = Environment.CreateDbContext();
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.Equal(attempt < 5 ? attempt : 0, user.AccessFailedCount);
            Assert.True(before.PasswordHash == user.PasswordHash);
            Assert.True(before.SecurityStamp == user.SecurityStamp);
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
            if (attempt == 5)
                Assert.InRange(user.LockoutEnd!.Value, started.AddMinutes(15), DateTimeOffset.UtcNow.AddMinutes(15));
            else
                Assert.Null(user.LockoutEnd);
        }
        using var locked = await caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
        {
            CurrentPassword = actor.Password,
            NewPassword = AccountAccessTests.Password("minimum")
        });
        await HttpAssert.ProblemAsync(locked, HttpStatusCode.Unauthorized);
        using var lockedBody = System.Text.Json.JsonDocument.Parse(await locked.Content.ReadAsStringAsync());
        Assert.Equal(StringConstants.AuthenticationRequired, lockedBody.RootElement.GetProperty("title").GetString());
        await using var verification = Environment.CreateDbContext();
        var lockedUser = await verification.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(0, lockedUser.AccessFailedCount);
        Assert.True(before.PasswordHash == lockedUser.PasswordHash);
        Assert.True(before.SecurityStamp == lockedUser.SecurityStamp);
        Assert.InRange(lockedUser.LockoutEnd!.Value, started.AddMinutes(15), DateTimeOffset.UtcNow.AddMinutes(15));
    }

    [Fact]
    public async Task ResetPassword_OnFailedPasswordLockout_ClearsOnlyCounterAndLockout()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.AccessFailedCount = 4;
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = actor.Id,
                BannedAt = DateTime.UtcNow.AddDays(-2),
                BannedUntil = DateTime.UtcNow.AddDays(-1),
                Reason = "expired restriction"
            });
            await arrange.SaveChangesAsync();
        }
        using var client = Environment.CreateClient();

        // Act
        using var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = AccountAccessTests.Password("minimum")
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Null(after.LockoutEnd);
        Assert.Equal(0, after.AccessFailedCount);
        Assert.Null(after.DeletedAt);
        Assert.True(after.LockoutEnabled);
        Assert.False(after.EmailConfirmed);
        var ban = await db.UserBans.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        Assert.Equal("expired restriction", ban.Reason);
        Assert.Null(ban.UnbannedAt);
        var fresh = await Environment.LoginAsync(new TestActor(actor.Id, actor.UserName, actor.Email, AccountAccessTests.Password("minimum")));
        using var bearer = Environment.CreateBearerClient(fresh);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }
}
