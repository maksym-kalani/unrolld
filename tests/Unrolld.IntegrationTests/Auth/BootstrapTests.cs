using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class BootstrapTests : IntegrationTestBase
{
    private static readonly string[] InitialRoles = ["Admin", "User"];
    private static readonly string[] OrdinaryRoles = ["User", "User"];
    private readonly SaveProbe _save = new();
    private readonly CommitProbe _commit = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_commit);
    }

    [Fact]
    public async Task Register_OnFirstAndLaterAccounts_AssignsOnlyInitialAdminThenUser()
    {
        // Arrange
        using var client = Environment.CreateClient();

        // Act
        using var first = await client.PostAsJsonAsync("/api/auth/register", AccountAccessTests.Registration());
        using var later = await client.PostAsJsonAsync("/api/auth/register", AccountAccessTests.Registration());

        // Assert
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, later.StatusCode);
        var initial = await first.Content.ReadFromJsonAsync<AuthResponse>();
        var ordinary = await later.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(initial);
        Assert.NotNull(ordinary);
        Assert.Equal("Admin", Role(initial));
        Assert.Equal("User", Role(ordinary));
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.Users.CountAsync());
        Assert.Equal(2, await db.UserRoles.CountAsync());
        Assert.Equal(2, await db.RefreshTokens.CountAsync());
        using var bearer = Environment.CreateBearerClient(initial);
        using var read = await bearer.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Fact]
    public async Task Register_OnConcurrentFirstAccounts_CommitsExactlyOneAdminAndRetriesStaleRole()
    {
        // Arrange
        using var leftClient = Environment.CreateClient();
        using var rightClient = Environment.CreateClient();
        var gate = new AsyncGate(2);
        int roleWrites = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<IdentityRole<long>>().Any(entry => entry.State == EntityState.Modified)
            && Interlocked.Increment(ref roleWrites) <= 2 ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var left = leftClient.PostAsJsonAsync("/api/auth/register", AccountAccessTests.Registration());
        var right = rightClient.PostAsJsonAsync("/api/auth/register", AccountAccessTests.Registration());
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
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var initial = await first.Content.ReadFromJsonAsync<AuthResponse>();
        var other = await second.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(initial);
        Assert.NotNull(other);
        Assert.Equal(InitialRoles, new[] { Role(initial), Role(other) }.Order());
        Assert.Equal(3, roleWrites);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.Users.CountAsync());
        Assert.Equal(2, await db.RefreshTokens.CountAsync());
        Assert.Equal(InitialRoles, await db.UserRoles.Join(db.Roles,
            membership => membership.RoleId, role => role.Id, (_, role) => role.Name).OrderBy(name => name).ToArrayAsync());
    }

    [Theory]
    [InlineData("password", HttpStatusCode.BadRequest)]
    [InlineData("user", HttpStatusCode.InternalServerError)]
    [InlineData("membership", HttpStatusCode.InternalServerError)]
    [InlineData("role-result", HttpStatusCode.BadRequest)]
    [InlineData("token", HttpStatusCode.InternalServerError)]
    [InlineData("commit", HttpStatusCode.InternalServerError)]
    public async Task Register_OnFirstAttemptFailure_RollsBackAndLeavesInitialAdminAvailable(string stage, HttpStatusCode status)
    {
        // Arrange
        using var client = Environment.CreateClient();
        await using var baseline = Environment.CreateDbContext();
        var stamp = await baseline.Roles.Where(role => role.Name == "Admin").Select(role => role.ConcurrencyStamp).SingleAsync();
        var request = AccountAccessTests.Registration();
        if (stage == "password")
            request.Password = "alllowercase";
        _commit.Fail = stage == "commit";
        _save.BeforeSave = db =>
        {
            bool fail = stage switch
            {
                "user" => db.ChangeTracker.Entries<User>().Any(entry => entry.State == EntityState.Added),
                "membership" or "role-result" => db.ChangeTracker.Entries<AppUserRole>().Any(entry => entry.State == EntityState.Added),
                "token" => db.ChangeTracker.Entries<RefreshToken>().Any(entry => entry.State == EntityState.Added),
                _ => false
            };
            if (fail)
            {
                if (stage == "role-result")
                    throw new DbUpdateConcurrencyException("injected-membership-concurrency");
                throw new InvalidOperationException("injected-registration-save-failure");
            }
            return Task.CompletedTask;
        };

        // Act
        using var failed = await client.PostAsJsonAsync("/api/auth/register", request);

        // Assert
        await HttpAssert.ProblemAsync(failed, status);
        await using (var db = Environment.CreateDbContext())
        {
            Assert.Empty(await db.Users.AsNoTracking().ToListAsync());
            Assert.Empty(await db.UserRoles.AsNoTracking().ToListAsync());
            Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
            Assert.Equal(stamp, await db.Roles.Where(role => role.Name == "Admin").Select(role => role.ConcurrencyStamp).SingleAsync());
        }
        _save.BeforeSave = null;
        _commit.Fail = false;
        using var success = await client.PostAsJsonAsync("/api/auth/register", AccountAccessTests.Registration());
        Assert.Equal(HttpStatusCode.Created, success.StatusCode);
        var auth = await success.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        Assert.Equal("Admin", Role(auth));
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("deleted")]
    [InlineData("disabled")]
    public async Task Register_OnExistingAccountWithoutAdmin_DoesNotElevateAnyAccount(string state)
    {
        // Arrange
        var existing = await Environment.CreateActorAsync("User");
        await using (var arrange = Environment.CreateDbContext())
        {
            var account = await arrange.Users.SingleAsync(user => user.Id == existing.Id);
            if (state == "deleted")
                account.DeletedAt = DateTime.UtcNow;
            if (state == "disabled")
                account.LockoutEnd = DateTimeOffset.MaxValue;
            await arrange.SaveChangesAsync();
        }
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", AccountAccessTests.Registration());

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        Assert.Equal("User", Role(auth));
        await using var db = Environment.CreateDbContext();
        Assert.Equal(OrdinaryRoles, await db.UserRoles.Join(db.Roles,
            membership => membership.RoleId, role => role.Id, (_, role) => role.Name).ToArrayAsync());
    }

    private static string Role(AuthResponse auth) => new JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken)
        .Claims.Single(claim => claim.Type == ClaimTypes.Role).Value;
}
