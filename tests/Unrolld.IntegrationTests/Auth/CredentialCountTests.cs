using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class CredentialCountTests : IntegrationTestBase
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
    public async Task Login_OnSixOverlappingIssuances_PreservesCredentialsAcrossSuccessOrSafeConflict()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var earlier = new List<AuthResponse>();
        for (int i = 0; i < 5; i++)
            earlier.Add(await Environment.LoginAsync(actor));
        await using var baseline = Environment.CreateDbContext();
        var userBefore = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var gate = new AsyncGate(6);
        var requests = new ConcurrentDictionary<Guid, Guid>();
        int arrivals = 0;
        _save.BeforeSave = db =>
        {
            var entry = db.ChangeTracker.Entries<AppUser>().FirstOrDefault(x => x.Entity.Id == actor.Id
                && x.State == EntityState.Modified);
            if (entry is null || !requests.TryAdd(db.ContextId.InstanceId,
                    entry.OriginalValues.GetValue<Guid>(nameof(AppUser.WriteRevision))))
                return Task.CompletedTask;
            Interlocked.Increment(ref arrivals);
            return gate.EnterAsync();
        };
        var before = DateTime.UtcNow;

        // Act
        var pending = Enumerable.Range(10, 6).Select(async partition =>
        {
            using var client = Environment.CreateClient(IPAddress.Parse($"127.0.0.{partition}"));
            using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                UserName = actor.UserName,
                Password = actor.Password
            });
            if (response.StatusCode != HttpStatusCode.OK)
            {
                await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
                return null;
            }
            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
            Assert.NotNull(auth);
            return auth;
        }).ToArray();
        try
        {
            await gate.Arrived;
            Assert.Equal(6, Volatile.Read(ref arrivals));
            Assert.Equal(6, requests.Count);
            Assert.All(requests.Values, revision => Assert.Equal(userBefore.WriteRevision, revision));
            Assert.All(pending, task => Assert.False(task.IsCompleted));
        }
        finally
        {
            gate.Release();
        }
        var outcomes = await Task.WhenAll(pending);
        var issued = outcomes.OfType<AuthResponse>().ToArray();
        _save.BeforeSave = null;

        // Assert
        Assert.InRange(issued.Length, 1, 6);
        var all = earlier.Concat(issued).ToArray();
        Assert.Equal(all.Length, all.Select(x => x.AccessToken).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(all.Length, all.Select(x => x.RefreshToken).Distinct(StringComparer.Ordinal).Count());
        await using (var db = Environment.CreateDbContext())
        {
            var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
            Assert.Equal(all.Length, tokens.Count);
            Assert.All(tokens, token =>
            {
                Assert.Null(token.RevokedAt);
                Assert.Null(token.RevokeReason);
                Assert.True(token.IsActive);
                Assert.Equal(64, token.Token.Length);
                Assert.DoesNotContain(all, auth => auth.RefreshToken == token.Token);
            });
            foreach (var auth in all)
                Assert.Single(tokens, token => token.Token == AccountAccessTests.Hash(auth.RefreshToken));
            foreach (var auth in issued)
            {
                var token = tokens.Single(x => x.Token == AccountAccessTests.Hash(auth.RefreshToken));
                Assert.InRange(token.ExpiresAt, before.AddDays(7).AddSeconds(-1), DateTime.UtcNow.AddDays(7));
            }
        }
        var replacements = new List<AuthResponse>();
        for (int i = 0; i < all.Length; i++)
        {
            var auth = all[i];
            using var bearer = Environment.CreateBearerClient(auth);
            using var read = await bearer.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            using var client = Environment.CreateClient(IPAddress.Parse($"127.0.0.{30 + i}"));
            using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
            var replacement = await refresh.Content.ReadFromJsonAsync<AuthResponse>();
            Assert.NotNull(replacement);
            Assert.False(auth.AccessToken == replacement.AccessToken);
            Assert.False(auth.RefreshToken == replacement.RefreshToken);
            replacements.Add(replacement);
            using var renewed = Environment.CreateBearerClient(replacement);
            using var renewedRead = await renewed.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.OK, renewedRead.StatusCode);
            await using var verify = Environment.CreateDbContext();
            var old = await verify.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(auth.RefreshToken));
            Assert.Equal(RevokeReason.Rotated, old.RevokeReason);
            var current = await verify.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(replacement.RefreshToken));
            Assert.True(current.IsActive);
            Assert.Null(current.RevokeReason);
        }
        await using var final = Environment.CreateDbContext();
        var finalTokens = await final.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        Assert.Equal(all.Length * 2, finalTokens.Count);
        Assert.Equal(all.Length, finalTokens.Count(x => x.RevokeReason == RevokeReason.Rotated));
        Assert.Equal(all.Length, replacements.Select(x => x.RefreshToken).Distinct(StringComparer.Ordinal).Count());
        var userAfter = await final.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(userBefore.PasswordHash == userAfter.PasswordHash);
        Assert.True(userBefore.SecurityStamp == userAfter.SecurityStamp);
        Assert.Equal(userBefore.AccessFailedCount, userAfter.AccessFailedCount);
        Assert.Equal(userBefore.LockoutEnd, userAfter.LockoutEnd);
        foreach (var replacement in replacements)
        {
            var stored = Assert.Single(finalTokens, x => x.Token == AccountAccessTests.Hash(replacement.RefreshToken));
            Assert.True(stored.IsActive);
            Assert.Null(stored.RevokeReason);
            Assert.DoesNotContain(replacements, auth => auth.RefreshToken == stored.Token);
        }
    }

    [Theory]
    [InlineData("success")]
    [InlineData("save")]
    [InlineData("commit")]
    public async Task Refresh_OnMoreThanFiveActiveCredentials_PreservesUnrelatedRows(string outcome)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        var unrelatedSecrets = Enumerable.Range(0, 6)
            .Select(_ => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))).ToArray();
        await using (var arrange = Environment.CreateDbContext())
        {
            var old = await arrange.RefreshTokens.SingleAsync(x => x.UserId == actor.Id);
            old.CreatedAt = DateTime.UtcNow.AddYears(-1);
            old.ExpiresAt = DateTime.UtcNow.AddDays(1);
            foreach (string secret in unrelatedSecrets)
            {
                arrange.RefreshTokens.Add(new RefreshToken
                {
                    Id = Guid.NewGuid(),
                    UserId = actor.Id,
                    Token = AccountAccessTests.Hash(secret),
                    CreatedAt = DateTime.UtcNow.AddDays(-1),
                    ExpiresAt = DateTime.UtcNow.AddDays(6)
                });
            }
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(7, before.Count);
        Assert.All(before, token => Assert.True(token.IsActive));
        var userBefore = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var originalRow = before.Single(x => x.Token == AccountAccessTests.Hash(original.RefreshToken));
        int saveFaults = 0;
        _save.BeforeSave = db =>
        {
            if (outcome == "save" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Added))
            {
                Interlocked.Increment(ref saveFaults);
                throw new InvalidOperationException("injected-count-removal-save-failure");
            }
            return Task.CompletedTask;
        };
        _commit.Fail = outcome == "commit";
        using var client = Environment.CreateClient();
        var started = DateTime.UtcNow;

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original.RefreshToken });
        _save.BeforeSave = null;
        _commit.Fail = false;

        // Assert
        AuthResponse? replacement = null;
        if (outcome == "success")
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            replacement = await response.Content.ReadFromJsonAsync<AuthResponse>();
            Assert.NotNull(replacement);
            Assert.False(original.RefreshToken == replacement.RefreshToken);
        }
        else
        {
            await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
            Assert.Equal(outcome == "save" ? 1 : 0, Volatile.Read(ref saveFaults));
            string marker = outcome == "save" ? "injected-count-removal-save-failure" : "injected-commit-failure";
            Assert.Contains(Environment.Logs.Entries, entry => entry.Exception?.Message == marker
                && entry.Category.EndsWith("ExceptionHandlingMiddleware", StringComparison.Ordinal));
            string body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("injected-", body, StringComparison.Ordinal);
            Assert.False(body.Contains(original.RefreshToken, StringComparison.Ordinal));
            Assert.False(body.Contains(original.AccessToken, StringComparison.Ordinal));
        }
        await using (var verify = Environment.CreateDbContext())
        {
            var after = await verify.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).OrderBy(x => x.Id).ToListAsync();
            Assert.Equal(outcome == "success" ? 8 : 7, after.Count);
            foreach (var expected in before.Where(x => outcome != "success" || x.Id != originalRow.Id))
            {
                var stored = Assert.Single(after, x => x.Id == expected.Id);
                Assert.Equal(expected.UserId, stored.UserId);
                Assert.True(expected.Token == stored.Token);
                Assert.Equal(expected.CreatedAt, stored.CreatedAt);
                Assert.Equal(expected.ExpiresAt, stored.ExpiresAt);
                Assert.Equal(expected.RevokedAt, stored.RevokedAt);
                Assert.Equal(expected.RevokeReason, stored.RevokeReason);
                Assert.True(stored.IsActive);
            }
            var userAfter = await verify.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.True(userBefore.SecurityStamp == userAfter.SecurityStamp);
            Assert.True(userBefore.PasswordHash == userAfter.PasswordHash);
            if (replacement is not null)
            {
                var old = Assert.Single(after, x => x.Id == originalRow.Id);
                Assert.Equal(originalRow.CreatedAt, old.CreatedAt);
                Assert.Equal(originalRow.ExpiresAt, old.ExpiresAt);
                Assert.Equal(RevokeReason.Rotated, old.RevokeReason);
                Assert.NotNull(old.RevokedAt);
                var current = Assert.Single(after, x => x.Token == AccountAccessTests.Hash(replacement.RefreshToken));
                Assert.Equal(64, current.Token.Length);
                Assert.False(current.Token == replacement.RefreshToken);
                Assert.Null(current.RevokedAt);
                Assert.Null(current.RevokeReason);
                Assert.InRange(current.ExpiresAt, started.AddDays(7).AddSeconds(-1), DateTime.UtcNow.AddDays(7));
            }
        }
        using var bearer = Environment.CreateBearerClient(replacement ?? original);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        if (outcome != "success")
        {
            using var retry = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original.RefreshToken });
            Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        }
    }
}
