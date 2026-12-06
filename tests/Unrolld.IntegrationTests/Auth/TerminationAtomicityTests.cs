using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class TerminationAtomicityTests : IntegrationTestBase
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
    [InlineData("logout", "save")]
    [InlineData("logout", "commit")]
    [InlineData("replay", "save")]
    [InlineData("replay", "commit")]
    public async Task Terminate_OnPersistenceFault_RollsBackStampAndEveryRefreshWrite(string operation, string failure)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        var second = await Environment.LoginAsync(actor);
        using var client = Environment.CreateBearerClient(second);
        if (operation == "replay")
        {
            using var rotation = await client.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = original.RefreshToken });
            Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
        }
        await using var baseline = Environment.CreateDbContext();
        var userBefore = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var before = await baseline.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).OrderBy(x => x.Id).ToListAsync();
        int saves = 0;
        _save.BeforeSave = db =>
        {
            if (failure == "save" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Modified))
            {
                Interlocked.Increment(ref saves);
                throw new InvalidOperationException("injected-termination-save-failure");
            }
            return Task.CompletedTask;
        };
        _commit.Fail = failure == "commit";

        // Act
        using var response = operation == "logout"
            ? await client.PostAsync("/api/auth/revoke", null)
            : await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original.RefreshToken });
        _save.BeforeSave = null;
        _commit.Fail = false;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal(failure == "save" ? 1 : 0, saves);
        await using (var db = Environment.CreateDbContext())
        {
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.True(userBefore.SecurityStamp == user.SecurityStamp);
            Assert.True(userBefore.ConcurrencyStamp == user.ConcurrencyStamp);
            var after = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).OrderBy(x => x.Id).ToListAsync();
            Assert.Equal(before.Count, after.Count);
            for (int i = 0; i < before.Count; i++)
            {
                Assert.Equal(before[i].Id, after[i].Id);
                Assert.Equal(before[i].RevokedAt, after[i].RevokedAt);
                Assert.Equal(before[i].RevokeReason, after[i].RevokeReason);
                Assert.Equal(before[i].ExpiresAt, after[i].ExpiresAt);
            }
        }
        Assert.Contains(Environment.Logs.Entries, x => x.Exception?.Message == (failure == "save"
            ? "injected-termination-save-failure" : "injected-commit-failure"));
        using var read = await client.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var retry = operation == "logout"
            ? await client.PostAsync("/api/auth/revoke", null)
            : await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original.RefreshToken });
        Assert.Equal(operation == "logout" ? HttpStatusCode.NoContent : HttpStatusCode.Unauthorized, retry.StatusCode);
        await using var verify = Environment.CreateDbContext();
        Assert.False(userBefore.SecurityStamp == (await verify.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp);
        Assert.All(await verify.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync(), x => Assert.NotNull(x.RevokedAt));
        if (operation == "replay")
            Assert.Equal(RevokeReason.Rotated,
                (await verify.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(original.RefreshToken))).RevokeReason);
    }

    [Theory]
    [InlineData("save")]
    [InlineData("commit")]
    public async Task Login_OnPersistenceFault_RollsBackSuccessfulProofAndNonzeroFailedCounter(string failure)
    {
        var actor = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            user.AccessFailedCount = 3;
            Assert.True((await manager.UpdateAsync(user)).Succeeded);
        });
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(3, before.AccessFailedCount);
        int reached = 0;
        _save.BeforeSave = db =>
        {
            if (failure == "save" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Added))
            {
                Interlocked.Increment(ref reached);
                throw new InvalidOperationException("injected-login-save-failure");
            }
            return Task.CompletedTask;
        };
        _commit.Fail = failure == "commit";
        using var client = Environment.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });
        _save.BeforeSave = null;
        _commit.Fail = false;

        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal(failure == "save" ? 1 : 0, reached);
        await using var verify = Environment.CreateDbContext();
        var after = await verify.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(before.WriteRevision, after.WriteRevision);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.True(before.ConcurrencyStamp == after.ConcurrencyStamp);
        Assert.True(before.PasswordHash == after.PasswordHash);
        var token = await verify.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        Assert.True(AccountAccessTests.Hash(original.RefreshToken) == token.Token);
        Assert.Null(token.RevokedAt);
        using var bearer = Environment.CreateBearerClient(original);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Theory]
    [InlineData("refresh")]
    [InlineData("logout")]
    public async Task Write_OnTwelveRealIdentityConflicts_ReturnsSafeConflictWithoutPartialCredentials(string operation)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateBearerClient(auth);
        Guid? requestContext = null;
        int attempts = 0;
        _save.BeforeSave = async db =>
        {
            if (!db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id && x.State == EntityState.Modified))
                return;
            requestContext ??= db.ContextId.InstanceId;
            if (requestContext != db.ContextId.InstanceId)
                return;
            Interlocked.Increment(ref attempts);
            await Environment.WithIdentityAsync(async manager =>
            {
                var user = await manager.FindByIdAsync(actor.Id);
                Assert.NotNull(user);
                Assert.True((await manager.UpdateAsync(user)).Succeeded);
            });
        };
        await using var baseline = Environment.CreateDbContext();
        var stamp = (await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp;

        // Act
        using var response = operation == "logout"
            ? await client.PostAsync("/api/auth/revoke", null)
            : await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        _save.BeforeSave = null;

        // Assert
        Assert.Equal(12, attempts);
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Concurrency", body, StringComparison.Ordinal);
        await using var verify = Environment.CreateDbContext();
        Assert.True(stamp == (await verify.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp);
        Assert.Null((await verify.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
        using var read = await client.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }
}
