using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class AccountWriteTests : IntegrationTestBase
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
    public async Task Login_OnSixOverlappingWriters_CompletesOrConflictsWithinTwoAttempts()
    {
        // Arrange
        const int participants = 6;
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var gates = Enumerable.Range(0, 2).Select(index => new AsyncGate(participants - index)).ToArray();
        var revisions = Enumerable.Range(0, 2).Select(_ => new ConcurrentBag<Guid>()).ToArray();
        var attempts = new ConcurrentDictionary<Guid, int>();
        var clients = Enumerable.Range(0, participants).Select(_ => Environment.CreateClient()).ToArray();
        _save.BeforeSave = async db =>
        {
            var entry = db.ChangeTracker.Entries<AppUser>().FirstOrDefault(x => x.Entity.Id == actor.Id
                && x.State == EntityState.Modified);
            if (entry is null)
                return;
            int attempt = attempts.AddOrUpdate(db.ContextId.InstanceId, 1, (_, current) => current + 1);
            if (attempt > 2)
                return;
            int index = attempt - 1;
            revisions[index].Add(entry.OriginalValues.GetValue<Guid>(nameof(AppUser.WriteRevision)));
            var entered = gates[index].EnterAsync();
            if (index > 0)
            {
                await gates[index].Arrived;
                gates[index].Release();
            }
            await entered;
        };

        // Act
        var requests = clients.Select(client => client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        })).ToArray();
        var responses = new List<HttpResponseMessage>();
        try
        {
            try
            {
                await gates[0].Arrived;
                Assert.Equal(participants, revisions[0].Count);
                Assert.All(requests, request => Assert.False(request.IsCompleted));
                Assert.All(revisions[0], revision => Assert.Equal(before.WriteRevision, revision));
            }
            finally
            {
                gates[0].Release();
            }
            responses.AddRange(await Task.WhenAll(requests));

            // Assert
            Assert.Equal(participants, attempts.Count);
            Assert.Equal(2, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
            foreach (var response in responses.Where(response => response.StatusCode != HttpStatusCode.OK))
                await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
            Assert.Equal(2, attempts.Values.Max());
            for (int index = 0; index < 2; index++)
            {
                Assert.Equal(participants - index, revisions[index].Count);
                Assert.Single(revisions[index].Distinct());
            }
            await using var db = Environment.CreateDbContext();
            var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
            Assert.Equal(2, tokens.Count);
            Assert.Equal(2, tokens.Select(token => token.Token).Distinct().Count());
            foreach (var response in responses.Where(response => response.StatusCode == HttpStatusCode.OK))
            {
                var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
                Assert.NotNull(auth);
                Assert.Single(tokens, token => token.Token == AccountAccessTests.Hash(auth.RefreshToken));
                using var bearer = Environment.CreateBearerClient(auth);
                using var read = await bearer.GetAsync("/api/game-systems");
                Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            }
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.True(before.SecurityStamp == user.SecurityStamp);
            Assert.Equal(0, user.AccessFailedCount);
        }
        finally
        {
            foreach (var gate in gates)
                gate.Release();
            foreach (var response in responses)
                response.Dispose();
            foreach (var client in clients)
                client.Dispose();
        }
    }

    [Fact]
    public async Task Refresh_OnOverlappingOriginalCredential_CommitsOneRotationWithoutDuplicates()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        var original = await Environment.LoginAsync(actor);
        string hash = AccountAccessTests.Hash(original.RefreshToken);
        using var leftClient = Environment.CreateClient();
        using var rightClient = Environment.CreateClient();
        var gate = new AsyncGate(2);
        int arrivals = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<RefreshToken>().Any(x => x.Entity.Token == hash
            && x.State == EntityState.Modified) && Interlocked.Increment(ref arrivals) <= 2
            ? gate.EnterAsync() : Task.CompletedTask;
        var request = new RefreshTokenRequest { RefreshToken = original.RefreshToken };

        // Act
        var left = leftClient.PostAsJsonAsync("/api/auth/refresh", request);
        var right = rightClient.PostAsJsonAsync("/api/auth/refresh", request);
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
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized },
            new[] { first.StatusCode, second.StatusCode }.Order());
        Assert.Equal(2, arrivals);
        await using var db = Environment.CreateDbContext();
        var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        Assert.Equal(2, tokens.Count);
        Assert.Equal(RevokeReason.Rotated, tokens.Single(x => x.Token == hash).RevokeReason);
        Assert.All(tokens, token => Assert.NotNull(token.RevokedAt));
    }

    [Theory]
    [InlineData("login")]
    [InlineData("refresh")]
    [InlineData("failed-login")]
    [InlineData("assign-role")]
    [InlineData("ban")]
    public async Task Write_OnCommitConcurrency_ReloadsWithoutDuplicateRelatedRows(string operation)
    {
        // Arrange
        var target = await Environment.CreateActorAsync(AppRoles.User);
        using var staff = await Environment.CreateAuthenticatedClientAsync(AppRoles.Admin);
        using var anonymous = Environment.CreateClient();
        var original = operation == "refresh" ? await Environment.LoginAsync(target) : null;
        int commits = 0;
        _commit.BeforeCommit = () =>
        {
            if (Interlocked.Increment(ref commits) < 2)
                throw new DbUpdateConcurrencyException("injected-commit-concurrency");
            return Task.CompletedTask;
        };

        // Act
        using var response = operation switch
        {
            "assign-role" => await staff.PostAsJsonAsync("/api/admin/assign-role", new AssignRoleRequest { UserName = target.UserName, Role = AppRoles.Moderator }),
            "ban" => await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "single retained record" }),
            "refresh" => await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original!.RefreshToken }),
            _ => await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                UserName = target.UserName,
                Password = operation == "failed-login" ? AccountAccessTests.Password("minimum") : target.Password
            })
        };
        _commit.BeforeCommit = null;

        // Assert
        Assert.Equal(2, commits);
        Assert.Equal(operation switch
        {
            "failed-login" => HttpStatusCode.Unauthorized,
            "login" or "refresh" => HttpStatusCode.OK,
            _ => HttpStatusCode.NoContent
        }, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(operation switch { "login" => 1, "refresh" => 2, _ => 0 },
            await db.RefreshTokens.CountAsync(x => x.UserId == target.Id));
        Assert.Equal(operation == "assign-role" ? 2 : 1, await db.UserRoles.CountAsync(x => x.UserId == target.Id));
        Assert.Equal(operation == "ban" ? 1 : 0, await db.UserBans.CountAsync(x => x.UserId == target.Id));
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(operation == "failed-login" ? 1 : 0, user.AccessFailedCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Login_OnPostCommitCallbackFailure_PreservesSingleCommittedOperationAndOriginalDiagnostic(bool concurrency)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateClient();
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        int startsBefore = _commit.StartedTransactions;
        int commitsBefore = _commit.CommitAttempts;
        Exception injected = concurrency
            ? new DbUpdateConcurrencyException("injected-post-commit-concurrency")
            : new InvalidOperationException("injected-post-commit-failure");
        _commit.AfterCommitFailure = injected;

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });

        // Assert
        Assert.Equal(1, _commit.StartedTransactions - startsBefore);
        Assert.Equal(1, _commit.CommitAttempts - commitsBefore);
        await using var db = Environment.CreateDbContext();
        var token = Assert.Single(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Null(token.RevokedAt);
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.NotEqual(before.WriteRevision, after.WriteRevision);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        await HttpAssert.ProblemAsync(response, concurrency ? HttpStatusCode.Conflict : HttpStatusCode.InternalServerError);
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("injected-", body, StringComparison.Ordinal);
        var diagnostic = Assert.Single(Environment.Logs.Entries, entry =>
            entry.Category == "Unrolld.Middleware.ExceptionHandlingMiddleware" && entry.Level == LogLevel.Error);
        Assert.True(ReferenceEquals(diagnostic.Exception, injected), "Middleware must log the original callback exception.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Login_OnPreCommitConcurrency_RetriesOnlyRolledBackAttemptsWithinTwoAttemptBudget(int failedAttempts)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateClient();
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        int startsBefore = _commit.StartedTransactions;
        int commitsBefore = _commit.CommitAttempts;
        int attempts = 0;
        _commit.BeforeCommit = () =>
        {
            if (Interlocked.Increment(ref attempts) <= failedAttempts)
                throw new DbUpdateConcurrencyException("injected-pre-commit-concurrency");
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });
        _commit.BeforeCommit = null;

        // Assert
        bool exhausted = failedAttempts == 2;
        int expectedAttempts = 2;
        Assert.Equal(expectedAttempts, attempts);
        Assert.Equal(expectedAttempts, _commit.StartedTransactions - startsBefore);
        Assert.Equal(expectedAttempts, _commit.CommitAttempts - commitsBefore);
        await using var db = Environment.CreateDbContext();
        var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        Assert.Equal(exhausted ? 0 : 1, tokens.Count);
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        if (exhausted)
        {
            Assert.Equal(before.WriteRevision, after.WriteRevision);
            await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
            Assert.DoesNotContain("injected-", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        else
        {
            Assert.NotEqual(before.WriteRevision, after.WriteRevision);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
            Assert.NotNull(auth);
            Assert.True(AccountAccessTests.Hash(auth.RefreshToken) == Assert.Single(tokens).Token);
            using var bearer = Environment.CreateBearerClient(auth);
            using var read = await bearer.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        }
    }

    [Theory]
    [InlineData("register")]
    [InlineData("revoke")]
    [InlineData("reset-password")]
    [InlineData("change-password")]
    [InlineData("failed-current-password")]
    public async Task Write_OnCommitFailure_RollsBackCompleteAccountOperation(string operation)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        var auth = await Environment.LoginAsync(actor);
        using var authenticated = Environment.CreateBearerClient(auth);
        using var anonymous = Environment.CreateClient();
        string resetToken = operation == "reset-password" ? await RecoveryTests.ResetTokenAsync(Environment, actor) : "unused";
        var registration = AccountAccessTests.Registration();
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var tokenBefore = await baseline.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        _commit.Fail = true;

        // Act
        using var response = operation switch
        {
            "register" => await anonymous.PostAsJsonAsync("/api/auth/register", registration),
            "revoke" => await authenticated.PostAsJsonAsync("/api/auth/revoke", new RefreshTokenRequest { RefreshToken = auth.RefreshToken }),
            "reset-password" => await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = actor.Email,
                Token = resetToken,
                NewPassword = AccountAccessTests.Password("minimum")
            }),
            _ => await authenticated.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
            {
                CurrentPassword = operation == "failed-current-password" ? AccountAccessTests.Password("minimum") : actor.Password,
                NewPassword = AccountAccessTests.Password("maximum")
            })
        };
        _commit.Fail = false;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.Users.AsNoTracking().AnyAsync(x => x.UserName == registration.UserName));
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.WriteRevision, after.WriteRevision);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        var tokenAfter = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        Assert.Equal(tokenBefore.Id, tokenAfter.Id);
        Assert.Equal(tokenBefore.RevokedAt, tokenAfter.RevokedAt);
    }

    [Theory]
    [InlineData("login", "ban")]
    [InlineData("refresh", "ban")]
    [InlineData("login", "delete")]
    [InlineData("refresh", "delete")]
    [InlineData("login", "role")]
    [InlineData("refresh", "role")]
    public async Task Issue_OnOverlappingAccountChange_RevalidatesOriginalProofBeforeRetry(string operation, string change)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        var original = await Environment.LoginAsync(actor);
        using var client = Environment.CreateClient();
        using var staff = await Environment.CreateAuthenticatedClientAsync(AppRoles.Admin);
        var gate = new AsyncGate();
        int arrivals = 0;
        _save.BeforeSave = db => (db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id
                && x.State == EntityState.Modified)
            || db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State is EntityState.Added or EntityState.Modified))
            && Interlocked.Increment(ref arrivals) == 1 ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var issuing = operation == "login"
            ? client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = actor.Password })
            : client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original.RefreshToken });
        try
        {
            await gate.Arrived;
            Assert.False(issuing.IsCompleted);
            using var changed = change switch
            {
                "ban" => await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = actor.Id, Reason = "concurrent restriction" }),
                "delete" => await staff.DeleteAsync("/api/users/" + actor.Id),
                _ => await staff.PostAsJsonAsync("/api/admin/assign-role", new AssignRoleRequest { UserName = actor.UserName, Role = AppRoles.Moderator })
            };
            Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
            Assert.False(issuing.IsCompleted);
        }
        finally
        {
            gate.Release();
        }
        using var response = await issuing;

        // Assert
        await using var db = Environment.CreateDbContext();
        var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        if (change == "role")
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var issued = await response.Content.ReadFromJsonAsync<AuthResponse>();
            Assert.NotNull(issued);
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(issued.AccessToken);
            Assert.Contains(jwt.Claims, claim => claim.Type == ClaimTypes.Role && claim.Value == AppRoles.Moderator);
            Assert.Equal(2, tokens.Count);
            Assert.Equal(operation == "login" ? 2 : 1, tokens.Count(token => token.RevokedAt == null));
        }
        else
        {
            await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
            if (change == "delete")
            {
                Assert.Empty(tokens);
                Assert.False(await db.Users.AnyAsync(x => x.Id == actor.Id));
            }
            else
            {
                Assert.Single(tokens);
                Assert.All(tokens, token => Assert.NotNull(token.RevokedAt));
                Assert.Single(await db.UserBans.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
            }
        }
    }

    [Fact]
    public async Task Login_OnHiddenIdentityConcurrency_RetriesAndCommitsFailedPasswordBeforeUnauthorized()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.Admin);
        using var client = Environment.CreateClient();
        int failures = 0;
        var revisions = new HashSet<Guid>();
        _save.BeforeSave = db =>
        {
            var entry = db.ChangeTracker.Entries<AppUser>().FirstOrDefault(x => x.State == EntityState.Modified
                && x.Entity.Id == actor.Id && x.Entity.AccessFailedCount == 1);
            if (entry is not null)
            {
                revisions.Add(entry.Entity.WriteRevision);
                if (Interlocked.Increment(ref failures) == 1)
                    throw new DbUpdateConcurrencyException("injected-identity-concurrency");
            }
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = AccountAccessTests.Password("minimum")
        });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal(2, failures);
        Assert.Equal(2, revisions.Count);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(1, (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).AccessFailedCount);
        Assert.Empty(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
    }

    [Fact]
    public async Task Login_OnRepeatedConcurrencyFailure_ReturnsSafeConflictAfterTwoCompleteAttempts()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateClient();
        int attempts = 0;
        _save.BeforeSave = db =>
        {
            if (db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Added))
            {
                Interlocked.Increment(ref attempts);
                throw new DbUpdateConcurrencyException("injected-concurrency-detail");
            }
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(2, attempts);
        Assert.DoesNotContain("injected-concurrency-detail", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Equal(0, (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).AccessFailedCount);
    }
}
