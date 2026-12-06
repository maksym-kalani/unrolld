using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class CredentialTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();
    private readonly CommitProbe _commit = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_commit);
    }

    [Fact]
    public async Task Refresh_OnValidOldCredential_RotatesHashAndSlidesExpiryWithoutAbsoluteAgeLimit()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var token = await arrange.RefreshTokens.SingleAsync(x => x.UserId == actor.Id);
            token.CreatedAt = DateTime.UtcNow.AddYears(-1);
            token.ExpiresAt = DateTime.UtcNow.AddDays(1);
            await arrange.SaveChangesAsync();
        }
        using var client = Environment.CreateClient();
        var before = DateTime.UtcNow;

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original.RefreshToken });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rotated = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(rotated);
        Assert.False(original.RefreshToken == rotated.RefreshToken);
        Assert.False(original.AccessToken == rotated.AccessToken);
        await using var db = Environment.CreateDbContext();
        var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        Assert.Equal(2, tokens.Count);
        var old = tokens.Single(x => x.Token == AccountAccessTests.Hash(original.RefreshToken));
        Assert.NotNull(old.RevokedAt);
        Assert.Equal(RevokeReason.Rotated, old.RevokeReason);
        var current = tokens.Single(x => x.Token == AccountAccessTests.Hash(rotated.RefreshToken));
        Assert.Null(current.RevokedAt);
        Assert.InRange(current.ExpiresAt, before.AddDays(7).AddSeconds(-1), DateTime.UtcNow.AddDays(7));
        using var bearer = Environment.CreateBearerClient(rotated);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var second = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = rotated.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        await using var verify = Environment.CreateDbContext();
        Assert.Equal(RevokeReason.Rotated,
            (await verify.RefreshTokens.AsNoTracking().SingleAsync(x => x.Id == old.Id)).RevokeReason);
    }

    [Theory]
    [InlineData("save")]
    [InlineData("commit")]
    public async Task Refresh_OnPreCommitPersistenceFailure_PreservesOriginalCredentialForRetry(string failure)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        var userBefore = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        using var client = Environment.CreateClient();
        bool saveReached = false;
        _save.BeforeSave = db =>
        {
            if (failure == "save" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Added))
            {
                saveReached = true;
                throw new InvalidOperationException("injected-refresh-credential-failure");
            }
            return Task.CompletedTask;
        };
        _commit.Fail = failure == "commit";

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        _save.BeforeSave = null;
        _commit.Fail = false;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal(failure == "save", saveReached);
        string failureMarker = failure == "save" ? "injected-refresh-credential-failure" : "injected-commit-failure";
        Assert.NotNull(Environment.Logs.Entries.FirstOrDefault(x => x.Exception?.Message == failureMarker
            && x.Category.EndsWith("ExceptionHandlingMiddleware", StringComparison.Ordinal)));
        string body = await response.Content.ReadAsStringAsync();
        Assert.False(body.Contains(auth.RefreshToken, StringComparison.Ordinal));
        Assert.False(body.Contains(auth.AccessToken, StringComparison.Ordinal));
        Assert.DoesNotContain("injected-", body, StringComparison.Ordinal);
        await using (var db = Environment.CreateDbContext())
        {
            var stored = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
            Assert.Equal(before.Id, stored.Id);
            Assert.True(before.Token == stored.Token);
            Assert.Equal(before.CreatedAt, stored.CreatedAt);
            Assert.Equal(before.ExpiresAt, stored.ExpiresAt);
            Assert.Null(stored.RevokedAt);
            Assert.Null(stored.RevokeReason);
            Assert.True(stored.IsActive);
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.True(userBefore.PasswordHash == user.PasswordHash);
            Assert.True(userBefore.SecurityStamp == user.SecurityStamp);
            Assert.Equal(userBefore.WriteRevision, user.WriteRevision);
        }
        using var retry = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var replacement = await retry.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(replacement);
        Assert.False(auth.RefreshToken == replacement.RefreshToken);
        await using var verify = Environment.CreateDbContext();
        var tokens = await verify.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        Assert.Equal(2, tokens.Count);
        Assert.Equal(RevokeReason.Rotated, tokens.Single(x => x.Id == before.Id).RevokeReason);
        var current = Assert.Single(tokens, x => x.Token == AccountAccessTests.Hash(replacement.RefreshToken));
        Assert.Null(current.RevokedAt);
        Assert.True(current.IsActive);
        using var bearer = Environment.CreateBearerClient(replacement);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("expired")]
    [InlineData("revoked")]
    public async Task Refresh_OnUnusableRecord_DeniesWithoutIssuanceOrStateChanges(string category)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var token = await arrange.RefreshTokens.SingleAsync(x => x.UserId == actor.Id);
            if (category == "expired")
                token.ExpiresAt = DateTime.UtcNow.AddDays(-1);
            if (category == "revoked")
            {
                token.RevokedAt = DateTime.UtcNow.AddMinutes(-1);
                token.RevokeReason = RevokeReason.SecurityRevocation;
            }
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest
        {
            RefreshToken = category == "unknown" ? Convert.ToBase64String(Guid.NewGuid().ToByteArray()) : auth.RefreshToken
        });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        var after = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(before.ExpiresAt, after.ExpiresAt);
        Assert.Equal(before.RevokedAt, after.RevokedAt);
        Assert.Equal(before.RevokeReason, after.RevokeReason);
    }

    [Fact]
    public async Task Refresh_OnRotatedReplay_CommitsActiveRefreshRevocationBeforeFailure()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateClient();
        using var rotation = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
        var replacement = await rotation.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(replacement);

        // Act
        using var replay = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });

        // Assert
        await HttpAssert.ProblemAsync(replay, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        Assert.Equal(2, tokens.Count);
        Assert.All(tokens, token => Assert.NotNull(token.RevokedAt));
        Assert.Equal(RevokeReason.Rotated, tokens.Single(x => x.Token == AccountAccessTests.Hash(auth.RefreshToken)).RevokeReason);
        Assert.Equal(RevokeReason.SecurityRevocation, tokens.Single(x => x.Token == AccountAccessTests.Hash(replacement.RefreshToken)).RevokeReason);
        using var later = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = replacement.RefreshToken });
        await HttpAssert.ProblemAsync(later, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_OnExpiredHistory_CleansStaleRowsAfterCommittedRotation()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var stale = await Environment.LoginAsync(actor);
        var current = await Environment.LoginAsync(actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var token = await arrange.RefreshTokens.SingleAsync(x => x.Token == AccountAccessTests.Hash(stale.RefreshToken));
            token.ExpiresAt = DateTime.UtcNow.AddDays(-1);
            await arrange.SaveChangesAsync();
        }
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = current.RefreshToken });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        Assert.Equal(2, tokens.Count);
        Assert.DoesNotContain(tokens, x => x.Token == AccountAccessTests.Hash(stale.RefreshToken));
        Assert.Contains(tokens, x => x.Token == AccountAccessTests.Hash(current.RefreshToken) && x.RevokeReason == RevokeReason.Rotated);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("wrong")]
    [InlineData("save-fault")]
    [InlineData("commit-fault")]
    public async Task ChangePassword_OnProofOrPersistenceOutcome_CommitsAllOrRollsBack(string category)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        var otherAuth = await Environment.LoginAsync(actor);
        var unrelated = await Environment.CreateActorAsync("User");
        var unrelatedAuth = await Environment.LoginAsync(unrelated);
        using var client = Environment.CreateBearerClient(auth);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var credentials = await baseline.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        _save.BeforeSave = db => category == "save-fault" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Modified)
            ? throw new InvalidOperationException("injected-password-credential-failure") : Task.CompletedTask;
        _commit.Fail = category == "commit-fault";
        string newPassword = AccountAccessTests.Password("maximum");

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
        {
            CurrentPassword = category == "wrong" ? AccountAccessTests.Password("minimum") : actor.Password,
            NewPassword = newPassword
        });
        _save.BeforeSave = null;
        _commit.Fail = false;

        // Assert
        if (category != "success")
        {
            await HttpAssert.ProblemAsync(response, category == "wrong" ? HttpStatusCode.Unauthorized : HttpStatusCode.InternalServerError);
            await using var db = Environment.CreateDbContext();
            var stored = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.True(before.PasswordHash == stored.PasswordHash);
            Assert.True(before.SecurityStamp == stored.SecurityStamp);
            Assert.Equal(category == "wrong" ? 1 : before.AccessFailedCount, stored.AccessFailedCount);
            var after = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
            Assert.Equal(credentials.Select(x => x.Id).Order(), after.Select(x => x.Id).Order());
            Assert.All(after, token => Assert.Null(token.RevokedAt));
            using var oldRead = await client.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.OK, oldRead.StatusCode);
            return;
        }
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await using (var db = Environment.CreateDbContext())
        {
            var stored = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.False(before.PasswordHash == stored.PasswordHash);
            Assert.False(before.SecurityStamp == stored.SecurityStamp);
            Assert.All(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync(), token => Assert.NotNull(token.RevokedAt));
        }
        using var staleRead = await client.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(staleRead, HttpStatusCode.Unauthorized);
        using var anonymous = Environment.CreateClient();
        foreach (var token in new[] { auth.RefreshToken, otherAuth.RefreshToken })
        {
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = token });
            await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        }
        using var oldLogin = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = actor.Password });
        await HttpAssert.ProblemAsync(oldLogin, HttpStatusCode.Unauthorized);
        using var newLogin = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = newPassword });
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        using var unrelatedClient = Environment.CreateBearerClient(unrelatedAuth);
        using var unrelatedRead = await unrelatedClient.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, unrelatedRead.StatusCode);
    }

    [Theory]
    [InlineData("minimum", "maximum")]
    [InlineData("maximum", "minimum")]
    public async Task ChangePassword_OnExactAcceptedBoundaries_RequiresFullCurrentProofAndPersistsNewPassword(string currentCategory, string newCategory)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        string current = AccountAccessTests.Password(currentCategory);
        string replacement = AccountAccessTests.Password(newCategory);
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.True((await manager.ChangePasswordAsync(user, actor.Password, current)).Succeeded);
        });
        var currentActor = new TestActor(actor.Id, actor.UserName, actor.Email, current);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(currentActor));

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest { CurrentPassword = current, NewPassword = replacement });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var changedActor = new TestActor(actor.Id, actor.UserName, actor.Email, replacement);
        var fresh = await Environment.LoginAsync(changedActor);
        using var bearer = Environment.CreateBearerClient(fresh);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Theory]
    [InlineData("current-short")]
    [InlineData("current-long")]
    [InlineData("current-nul")]
    [InlineData("new-short")]
    [InlineData("new-long")]
    [InlineData("new-nul")]
    [InlineData("new-uppercase")]
    [InlineData("new-lowercase")]
    [InlineData("new-digit")]
    [InlineData("new-special")]
    public async Task ChangePassword_OnInvalidField_PreservesPasswordStampAndCredentials(string category)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateBearerClient(auth);
        bool current = category.StartsWith("current-", StringComparison.Ordinal);
        string value = AccountAccessTests.Password(category[(category.IndexOf('-') + 1)..]);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
        {
            CurrentPassword = current ? value : actor.Password,
            NewPassword = current ? AccountAccessTests.Password("minimum") : value
        });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }
}
