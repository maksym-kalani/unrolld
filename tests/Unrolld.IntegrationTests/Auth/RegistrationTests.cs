using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class RegistrationTests : IntegrationTestBase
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
    public async Task Register_OnMembershipResultRejection_RollsBackAccountWithoutCredentials()
    {
        // Arrange
        Environment.ConfigureServices = services =>
            services.AddScoped<IUserValidator<AppUser>, RegistrationRoleValidator>();
        await Environment.RestartAsync();
        var request = AccountAccessTests.Registration();
        using var client = Environment.CreateClient();
        await using var baseline = Environment.CreateDbContext();
        int users = await baseline.Users.CountAsync();
        int memberships = await baseline.UserRoles.CountAsync();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", request);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("injected-membership-result-rejection", body, StringComparison.Ordinal);
        Assert.Contains(Environment.Logs.Entries, entry => entry.Level == LogLevel.Error &&
            entry.Exception is InvalidOperationException exception &&
            exception.Message.Contains("InjectedMembershipRejection", StringComparison.Ordinal));
        await using var db = Environment.CreateDbContext();
        Assert.Equal(users, await db.Users.AsNoTracking().CountAsync());
        Assert.Equal(memberships, await db.UserRoles.AsNoTracking().CountAsync());
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("membership")]
    [InlineData("credential")]
    [InlineData("commit")]
    public async Task Register_OnRequiredWriteFailure_RollsBackAccountAndMembership(string fault)
    {
        // Arrange
        var request = AccountAccessTests.Registration();
        using var client = Environment.CreateClient();
        await using var baseline = Environment.CreateDbContext();
        int users = await baseline.Users.CountAsync();
        int memberships = await baseline.UserRoles.CountAsync();
        var injected = new InvalidOperationException("injected-registration-write-failure");
        _save.BeforeSave = db =>
            (fault == "credential" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Added)) ||
            (fault == "membership" && db.ChangeTracker.Entries<AppUserRole>().Any(x => x.State == EntityState.Added))
                ? throw injected : Task.CompletedTask;
        _commit.Fail = fault == "commit";

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", request);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("injected-", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Environment.Logs.Entries, entry => entry.Level == LogLevel.Error &&
            (fault == "commit"
                ? entry.Exception is InvalidOperationException { Message: "injected-commit-failure" }
                : ReferenceEquals(entry.Exception, injected)));
        await using var db = Environment.CreateDbContext();
        Assert.Equal(users, await db.Users.AsNoTracking().CountAsync());
        Assert.Equal(memberships, await db.UserRoles.AsNoTracking().CountAsync());
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("membership", 2)]
    [InlineData("credential", 2)]
    [InlineData("commit", 2)]
    [InlineData("membership", 12)]
    [InlineData("credential", 12)]
    [InlineData("commit", 12)]
    public async Task Register_OnConcurrency_RetriesWholeOperationWithFreshAccountsWithinSharedBudget(
        string boundary, int failedAttempts)
    {
        // Arrange
        var request = AccountAccessTests.Registration();
        using var client = Environment.CreateClient();
        var accounts = new List<AppUser>();
        int faults = 0;
        _save.BeforeSave = db =>
        {
            var added = db.ChangeTracker.Entries<AppUser>().SingleOrDefault(x => x.State == EntityState.Added);
            if (added is not null)
                accounts.Add(added.Entity);
            bool fail = boundary == "membership"
                ? db.ChangeTracker.Entries<AppUserRole>().Any(x => x.State == EntityState.Added)
                : boundary == "credential" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Added);
            if (fail && ++faults <= failedAttempts)
                throw new DbUpdateConcurrencyException("injected-registration-concurrency");
            return Task.CompletedTask;
        };
        _commit.BeforeCommit = () =>
        {
            if (boundary == "commit" && ++faults <= failedAttempts)
                throw new DbUpdateConcurrencyException("injected-registration-concurrency");
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", request);
        _save.BeforeSave = null;
        _commit.BeforeCommit = null;

        // Assert
        bool exhausted = failedAttempts == 12;
        int attempts = exhausted ? 12 : failedAttempts + 1;
        Assert.Equal(attempts, accounts.Count);
        Assert.Equal(attempts, faults);
        Assert.Equal(attempts, accounts.Select(user => user.Id).Distinct().Count());
        Assert.Equal(attempts, accounts.Select(user => user.WriteRevision).Distinct().Count());
        Assert.All(accounts, user => Assert.NotEqual(Guid.Empty, user.WriteRevision));
        await using var db = Environment.CreateDbContext();
        Assert.Equal(exhausted ? 1 : 2, await db.Users.AsNoTracking().CountAsync());
        Assert.Equal(exhausted ? 1 : 2, await db.UserRoles.AsNoTracking().CountAsync());
        Assert.Equal(exhausted ? 0 : 1, await db.RefreshTokens.AsNoTracking().CountAsync());
        if (exhausted)
        {
            await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
            Assert.Contains("Account changed concurrently. Please retry.", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            Assert.DoesNotContain("injected-", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            return;
        }
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        var stored = await db.Users.AsNoTracking().SingleAsync(user => user.UserName == request.UserName);
        Assert.Equal(accounts[^1].Id, stored.Id);
        Assert.Equal(accounts[^1].WriteRevision, stored.WriteRevision);
        Assert.Equal(stored.Id, (await db.RefreshTokens.AsNoTracking().SingleAsync()).UserId);
        Assert.Equal(stored.Id, (await db.UserRoles.AsNoTracking().SingleAsync(link => link.UserId == stored.Id)).UserId);
        using var bearer = Environment.CreateBearerClient(auth);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var renewed = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest
        {
            RefreshToken = auth.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Register_OnPostCommitCallbackFailure_ReturnsFailureButKeepsCommittedAccount(bool concurrency)
    {
        // Arrange
        var request = AccountAccessTests.Registration();
        using var client = Environment.CreateClient();
        Exception injected = concurrency
            ? new DbUpdateConcurrencyException("injected-post-commit-concurrency")
            : new InvalidOperationException("injected-post-commit-failure");
        _commit.AfterCommitFailure = injected;
        int attempts = 0;
        _commit.BeforeStart = () =>
        {
            attempts++;
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", request);

        // Assert
        await HttpAssert.ProblemAsync(response, concurrency ? HttpStatusCode.Conflict : HttpStatusCode.InternalServerError);
        Assert.Equal(1, attempts);
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", body, StringComparison.OrdinalIgnoreCase);
        await using var db = Environment.CreateDbContext();
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.UserName == request.UserName);
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == user.Id).ToListAsync());
        Assert.Single(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == user.Id).ToListAsync());
        Assert.Contains(Environment.Logs.Entries, entry => ReferenceEquals(entry.Exception, injected));
    }
}
