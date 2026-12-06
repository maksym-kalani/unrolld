using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

    [Fact]
    public async Task Register_OnPostCommitCallbackFailure_ReturnsFailureButKeepsCommittedAccount()
    {
        // Arrange
        var request = AccountAccessTests.Registration();
        using var client = Environment.CreateClient();
        _commit.FailAfterCommit = true;

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", request);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", body, StringComparison.OrdinalIgnoreCase);
        await using var db = Environment.CreateDbContext();
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.UserName == request.UserName);
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == user.Id).ToListAsync());
        Assert.Single(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == user.Id).ToListAsync());
        Assert.Contains(Environment.Logs.Entries, entry => entry.Level == LogLevel.Error &&
            entry.Exception is InvalidOperationException { Message: "injected-post-commit-failure" });
    }
}
