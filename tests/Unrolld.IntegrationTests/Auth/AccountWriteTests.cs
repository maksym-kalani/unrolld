using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class AccountWriteTests : IntegrationTestBase
{
    private readonly CommitProbe _commit = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_commit);

    [Fact]
    public async Task Login_OnNativeConcurrency_FailsOnceAndRollsBackWithoutReplay()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateClient();
        int attempts = 0;
        _commit.BeforeCommit = () =>
        {
            Interlocked.Increment(ref attempts);
            throw new DbUpdateConcurrencyException("single-attempt-conflict");
        };

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });
        _commit.BeforeCommit = null;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(1, attempts);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Equal(0, (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).AccessFailedCount);
    }

    [Fact]
    public async Task ForgotPassword_OnEligibleAccount_ReadsWithoutAccountWriteOrTransaction()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateClient();
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        int startsBefore = _commit.StartedTransactions;
        int commitsBefore = _commit.CommitAttempts;

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = actor.Email });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(startsBefore, _commit.StartedTransactions);
        Assert.Equal(commitsBefore, _commit.CommitAttempts);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(System.Text.Json.JsonSerializer.Serialize(before) == System.Text.Json.JsonSerializer.Serialize(after));
    }

    [Theory]
    [InlineData("login")]
    [InlineData("refresh")]
    [InlineData("failed-login")]
    [InlineData("assign-role")]
    [InlineData("ban")]
    public async Task Write_OnCommitConcurrency_RollsBackWithoutRetryOrDuplicateRows(string operation)
    {
        // Arrange
        var target = await Environment.CreateActorAsync(AppRoles.User);
        using var staff = await Environment.CreateAuthenticatedClientAsync(AppRoles.Admin);
        using var anonymous = Environment.CreateClient();
        var original = operation == "refresh" ? await Environment.LoginAsync(target) : null;
        int commits = 0;
        _commit.BeforeCommit = () =>
        {
            Interlocked.Increment(ref commits);
            throw new DbUpdateConcurrencyException("injected-commit-concurrency");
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
        Assert.Equal(1, commits);
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(operation == "refresh" ? 1 : 0, await db.RefreshTokens.CountAsync(x => x.UserId == target.Id));
        Assert.Equal(1, await db.UserRoles.CountAsync(x => x.UserId == target.Id));
        Assert.Empty(await db.UserBans.Where(x => x.UserId == target.Id).ToListAsync());
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(0, user.AccessFailedCount);
        if (original is not null)
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == target.Id)).RevokedAt);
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
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        var tokenAfter = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        Assert.Equal(tokenBefore.Id, tokenAfter.Id);
        Assert.Equal(tokenBefore.RevokedAt, tokenAfter.RevokedAt);
    }
}
