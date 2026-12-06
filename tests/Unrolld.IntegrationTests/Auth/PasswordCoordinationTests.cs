using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class PasswordCoordinationTests : IntegrationTestBase
{
    private readonly QueryProbe _query = new();
    private readonly SaveProbe _save = new();
    private readonly CommitProbe _commit = new();
    private readonly PasswordValidationProbe _validation = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_query);
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_commit);
        Environment.ConfigureServices = services => services.AddSingleton<IPasswordValidator<AppUser>>(_validation);
    }

    [Theory]
    [InlineData("reset", 11)]
    [InlineData("reset", 12)]
    [InlineData("change", 11)]
    [InlineData("change", 12)]
    [InlineData("wrong", 11)]
    [InlineData("wrong", 12)]
    public async Task PasswordWrite_OnCommitConcurrency_UsesOneTwelveAttemptBudget(string operation, int conflicts)
    {
        var actor = await Environment.CreateActorAsync(AppRoles.Admin);
        var auth = await Environment.LoginAsync(actor);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var availability = await baseline.AdminAvailability.AsNoTracking().SingleAsync();
        int attempts = 0;
        _commit.BeforeCommit = () =>
        {
            if (Interlocked.Increment(ref attempts) <= conflicts)
                throw new DbUpdateConcurrencyException("injected-password-commit-concurrency");
            return Task.CompletedTask;
        };
        using var caller = Environment.CreateBearerClient(auth);
        using var anonymous = Environment.CreateClient();
        string currentPassword = operation == "wrong" ? AccountAccessTests.Password("maximum") : actor.Password;

        using var response = operation == "reset"
            ? await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = actor.Email,
                Token = proof,
                NewPassword = AccountAccessTests.Password("minimum")
            })
            : await caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
            {
                CurrentPassword = currentPassword,
                NewPassword = AccountAccessTests.Password("minimum")
            });
        _commit.BeforeCommit = null;

        Assert.Equal(12, attempts);
        bool committed = conflicts == 11;
        var expected = !committed ? HttpStatusCode.Conflict : operation switch
        {
            "reset" => HttpStatusCode.OK,
            "change" => HttpStatusCode.NoContent,
            _ => HttpStatusCode.Unauthorized
        };
        Assert.Equal(expected, response.StatusCode);
        if (expected is HttpStatusCode.Conflict or HttpStatusCode.Unauthorized)
            await HttpAssert.ProblemAsync(response, expected);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        bool passwordChanged = committed && operation != "wrong";
        Assert.Equal(passwordChanged, before.PasswordHash != after.PasswordHash);
        Assert.Equal(passwordChanged, before.SecurityStamp != after.SecurityStamp);
        Assert.Equal(committed, before.WriteRevision != after.WriteRevision);
        Assert.Equal(committed, availability.Revision != (await db.AdminAvailability.AsNoTracking().SingleAsync()).Revision);
        Assert.Equal(committed && operation == "wrong" ? 1 : 0, after.AccessFailedCount);
        Assert.Null(after.LockoutEnd);
        Assert.Equal(passwordChanged, (await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt is not null);
    }

    [Theory]
    [InlineData("reset", true)]
    [InlineData("change", true)]
    [InlineData("reset", false)]
    [InlineData("change", false)]
    public async Task PasswordWrite_OnPostCommitFault_DoesNotRetryCommittedOperation(string operation, bool concurrency)
    {
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        var auth = await Environment.LoginAsync(actor);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.AccessFailedCount = 3;
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var tokenBefore = await baseline.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        string message = concurrency ? "injected-post-commit-concurrency" : "injected-post-commit-failure";
        Exception originalException = concurrency
            ? new DbUpdateConcurrencyException(message)
            : new InvalidOperationException(message);
        int attempts = 0;
        int committed = 0;
        _commit.BeforeCommit = () =>
        {
            Interlocked.Increment(ref attempts);
            return Task.CompletedTask;
        };
        _commit.AfterCommit = () =>
        {
            Interlocked.Increment(ref committed);
            throw originalException;
        };
        using var anonymous = Environment.CreateClient();
        using var caller = Environment.CreateBearerClient(auth);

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
        _commit.BeforeCommit = null;
        _commit.AfterCommit = null;

        await HttpAssert.ProblemAsync(response,
            concurrency ? HttpStatusCode.Conflict : HttpStatusCode.InternalServerError);
        Assert.Equal(1, attempts);
        Assert.Equal(1, committed);
        var diagnostic = Assert.Single(Environment.Logs.Entries, entry =>
            entry.Category.EndsWith("ExceptionHandlingMiddleware", StringComparison.Ordinal));
        Assert.Same(originalException, diagnostic.Exception);
        Assert.IsType(concurrency ? typeof(DbUpdateConcurrencyException) : typeof(InvalidOperationException),
            diagnostic.Exception);
        Assert.Equal(message, diagnostic.Exception.Message);
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("injected-", body, StringComparison.Ordinal);
        Assert.False(body.Contains(actor.Password, StringComparison.Ordinal));
        Assert.False(body.Contains(proof, StringComparison.Ordinal));
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.PasswordHash != after.PasswordHash);
        Assert.True(before.SecurityStamp != after.SecurityStamp);
        Assert.NotEqual(before.WriteRevision, after.WriteRevision);
        Assert.Equal(0, after.AccessFailedCount);
        Assert.Null(after.LockoutEnd);
        var tokenAfter = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id);
        Assert.Equal(tokenBefore.Id, tokenAfter.Id);
        Assert.True(tokenBefore.Token == tokenAfter.Token);
        Assert.NotNull(tokenAfter.RevokedAt);
        Assert.Equal(RevokeReason.SecurityRevocation, tokenAfter.RevokeReason);
        using var read = await caller.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(read, HttpStatusCode.Unauthorized);
        using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest
        {
            RefreshToken = auth.RefreshToken
        });
        await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.True(await manager.CheckPasswordAsync(user, AccountAccessTests.Password("minimum")));
        });
    }

    [Theory]
    [InlineData("reset")]
    [InlineData("change")]
    [InlineData("wrong")]
    [InlineData("fifth-failure")]
    public async Task PasswordWrite_OnOverlappingOtherAdminDeletion_RechecksWorkingAvailability(string operation)
    {
        var deleting = await Environment.CreateActorAsync(AppRoles.Admin);
        var remaining = await Environment.CreateActorAsync(AppRoles.Admin);
        var deletingAuth = await Environment.LoginAsync(deleting);
        var remainingAuth = await Environment.LoginAsync(remaining);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, remaining);
        await using (var arrange = Environment.CreateDbContext())
        {
            var seeded = await arrange.Users.SingleAsync(x => x.Id != deleting.Id && x.Id != remaining.Id);
            seeded.PasswordHash = null;
            var user = await arrange.Users.SingleAsync(x => x.Id == remaining.Id);
            user.AccessFailedCount = operation == "wrong" ? 3 : 4;
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == remaining.Id);
        var availability = await baseline.AdminAvailability.AsNoTracking().SingleAsync();
        var deletionGate = new AsyncGate();
        var passwordGate = new AsyncGate();
        int deletionArrivals = 0;
        int passwordArrivals = 0;
        int availabilityReads = 0;
        _query.BeforeRead = sql =>
        {
            if (sql.Contains(".\"Id\" <>", StringComparison.Ordinal)
                && sql.Contains("\"PasswordHash\"", StringComparison.Ordinal))
                Interlocked.Increment(ref availabilityReads);
            return Task.CompletedTask;
        };
        _save.BeforeSave = async db =>
        {
            if (db.ChangeTracker.Entries<AppUser>().Any(entry => entry.Entity.Id == deleting.Id
                && entry.State == EntityState.Deleted) && Interlocked.Increment(ref deletionArrivals) == 1)
                await deletionGate.EnterAsync();
            if (db.ChangeTracker.Entries<AppUser>().Any(entry => entry.Entity.Id == remaining.Id
                && entry.State == EntityState.Modified) && Interlocked.Increment(ref passwordArrivals) == 1)
                await passwordGate.EnterAsync();
        };
        using var deletingClient = Environment.CreateBearerClient(deletingAuth);
        using var remainingClient = Environment.CreateBearerClient(remainingAuth);
        using var anonymous = Environment.CreateClient();

        var deletionTask = deletingClient.DeleteAsync("/api/users/me");
        Task<HttpResponseMessage>? passwordTask = null;
        try
        {
            await deletionGate.Arrived;
            string currentPassword = operation is "wrong" or "fifth-failure"
                ? AccountAccessTests.Password("maximum") : remaining.Password;
            passwordTask = operation == "reset"
                ? anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
                {
                    Email = remaining.Email,
                    Token = proof,
                    NewPassword = AccountAccessTests.Password("minimum")
                })
                : remainingClient.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
                {
                    CurrentPassword = currentPassword,
                    NewPassword = AccountAccessTests.Password("minimum")
                });
            await passwordGate.Arrived;
            Assert.Equal(1, deletionArrivals);
            Assert.Equal(1, passwordArrivals);
            Assert.False(deletionTask.IsCompleted);
            Assert.False(passwordTask.IsCompleted);
            passwordGate.Release();
            using var password = await passwordTask.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(operation switch
            {
                "reset" => HttpStatusCode.OK,
                "change" => HttpStatusCode.NoContent,
                _ => HttpStatusCode.Unauthorized
            }, password.StatusCode);
        }
        finally
        {
            passwordGate.Release();
            deletionGate.Release();
        }
        using var deletion = await deletionTask.WaitAsync(TimeSpan.FromSeconds(15));
        _save.BeforeSave = null;
        _query.BeforeRead = null;

        Assert.Equal(operation == "fifth-failure" ? HttpStatusCode.Conflict : HttpStatusCode.NoContent,
            deletion.StatusCode);
        Assert.True(availabilityReads >= 2);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == remaining.Id);
        Assert.NotEqual(availability.Revision, (await db.AdminAvailability.AsNoTracking().SingleAsync()).Revision);
        Assert.NotEqual(before.WriteRevision, after.WriteRevision);
        Assert.Equal(operation is "reset" or "change", before.PasswordHash != after.PasswordHash);
        Assert.Equal(operation is "reset" or "change", before.SecurityStamp != after.SecurityStamp);
        Assert.Equal(operation == "wrong" ? 4 : 0, after.AccessFailedCount);
        Assert.Equal(operation == "fifth-failure", after.LockoutEnd > DateTimeOffset.UtcNow);
        Assert.Equal(operation == "fifth-failure", await db.Users.AnyAsync(x => x.Id == deleting.Id));
        Assert.Empty(await db.UserBans.AsNoTracking().ToListAsync());
        if (operation == "fifth-failure")
        {
            using var working = await deletingClient.GetAsync("/api/users");
            Assert.Equal(HttpStatusCode.OK, working.StatusCode);
            using var locked = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                UserName = remaining.UserName,
                Password = remaining.Password
            });
            await HttpAssert.ProblemAsync(locked, HttpStatusCode.Unauthorized);
        }
        else
        {
            string password = operation is "reset" or "change"
                ? AccountAccessTests.Password("minimum") : remaining.Password;
            using var working = Environment.CreateBearerClient(await Environment.LoginAsync(
                new TestActor(remaining.Id, remaining.UserName, remaining.Email, password)));
            using var read = await working.GetAsync("/api/users");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        }
    }

    [Theory]
    [InlineData("before-coordination")]
    [InlineData("first-account-read")]
    public async Task ChangePassword_OnResetBeforeFirstCoordinatedBoundary_RejectsOriginalBearer(string boundaryPosition)
    {
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        var auth = await Environment.LoginAsync(actor);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var boundary = new AsyncGate();
        int reads = 0;
        int validations = 0;
        if (boundaryPosition == "before-coordination")
        {
            _validation.BeforeValidation = () => Interlocked.Increment(ref validations) == 1
                ? boundary.EnterAsync() : Task.CompletedTask;
        }
        else
        {
            _query.BeforeCommand = command => command.CommandText.Contains("FROM \"AspNetUsers\"", StringComparison.Ordinal)
                && command.Parameters.Cast<System.Data.Common.DbParameter>().Any(parameter => Equals(parameter.Value, actor.Id))
                && Interlocked.Increment(ref reads) == 2 ? boundary.EnterAsync() : Task.CompletedTask;
        }
        using var caller = Environment.CreateBearerClient(auth);
        using var anonymous = Environment.CreateClient();

        var changing = caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
        {
            CurrentPassword = actor.Password,
            NewPassword = AccountAccessTests.Password("minimum")
        });
        try
        {
            await boundary.Arrived;
            Assert.Equal(boundaryPosition == "before-coordination" ? 1 : 0, validations);
            Assert.Equal(boundaryPosition == "first-account-read" ? 2 : 0, reads);
            Assert.False(changing.IsCompleted);
            using var reset = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = actor.Email,
                Token = proof,
                NewPassword = actor.Password
            });
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
            Assert.False(changing.IsCompleted);
        }
        finally
        {
            boundary.Release();
        }
        using var response = await changing.WaitAsync(TimeSpan.FromSeconds(15));
        _query.BeforeCommand = null;
        _validation.BeforeValidation = null;

        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.SecurityStamp != after.SecurityStamp);
        Assert.Equal(0, after.AccessFailedCount);
        Assert.Null(after.LockoutEnd);
        Assert.All(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync(),
            token => Assert.NotNull(token.RevokedAt));
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.True(await manager.CheckPasswordAsync(user, actor.Password));
            Assert.False(await manager.CheckPasswordAsync(user, AccountAccessTests.Password("minimum")));
        });
        using var oldRead = await caller.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(oldRead, HttpStatusCode.Unauthorized);
    }
}
