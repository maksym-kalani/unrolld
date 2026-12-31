using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Unrolld.Business.Constants;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class AccountAccessTests : IntegrationTestBase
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
    public async Task Register_OnValidInput_PersistsIdentityMembershipAndHashedCredentials()
    {
        // Arrange
        using var client = Environment.CreateClient();
        using var bootstrap = await client.PostAsJsonAsync("/api/auth/register", Registration());
        Assert.Equal(HttpStatusCode.Created, bootstrap.StatusCode);
        var request = Registration();
        var before = DateTime.UtcNow;

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        await using var db = Environment.CreateDbContext();
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.UserName == request.UserName);
        Assert.Equal(request.Email, user.Email);
        Assert.Equal(request.UserName.ToUpperInvariant(), user.NormalizedUserName);
        Assert.Equal(request.Email.ToUpperInvariant(), user.NormalizedEmail);
        Assert.False(user.EmailConfirmed);
        Assert.InRange(user.CreatedAt, before.AddSeconds(-1), DateTime.UtcNow);
        Assert.NotNull(user.PasswordHash);
        Assert.False(user.PasswordHash.Contains(request.Password, StringComparison.Ordinal));
        Assert.Equal("User", await db.UserRoles.Where(x => x.UserId == user.Id)
            .Join(db.Roles, link => link.RoleId, role => role.Id, (_, role) => role.Name).SingleAsync());
        var token = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == user.Id);
        Assert.True(token.Token == Hash(auth.RefreshToken));
        Assert.Equal(64, token.Token.Length);
        Assert.Equal(64, Convert.FromBase64String(auth.RefreshToken).Length);
        Assert.InRange(token.ExpiresAt - token.CreatedAt, TimeSpan.FromDays(7).Subtract(TimeSpan.FromSeconds(1)), TimeSpan.FromDays(7));
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken);
        Assert.Equal("HS256", jwt.Header.Alg);
        Assert.Equal(user.Id.ToString(CultureInfo.InvariantCulture), jwt.Subject);
        Assert.Equal(user.Email, jwt.Claims.Single(x => x.Type == "email").Value);
        Assert.Equal(user.UserName, jwt.Claims.Single(x => x.Type == "username").Value);
        Assert.True(jwt.Claims.Single(x => x.Type == "stamp").Value == user.SecurityStamp);
        Assert.False(string.IsNullOrWhiteSpace(jwt.Id));
        Assert.Contains(jwt.Claims, x => x.Type == ClaimTypes.Role && x.Value == "User");
        Assert.InRange(jwt.ValidTo, before.AddMinutes(15).AddSeconds(-1), DateTime.UtcNow.AddMinutes(15));
        Assert.InRange(auth.ExpiresAt, before.AddMinutes(15).AddSeconds(-1), DateTime.UtcNow.AddMinutes(15));
        using var bearer = Environment.CreateBearerClient(auth);
        using var read = await bearer.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Theory]
    [InlineData("username")]
    [InlineData("email")]
    [InlineData("both")]
    public async Task Register_OnDuplicate_ReturnsDistinctConflictWithoutNewRows(string duplicate)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var request = Registration();
        if (duplicate is "username" or "both")
            request.UserName = actor.UserName.ToUpperInvariant();
        if (duplicate is "email" or "both")
            request.Email = actor.Email.ToUpperInvariant();
        using var client = Environment.CreateClient();
        await using var baseline = Environment.CreateDbContext();
        int count = await baseline.Users.CountAsync();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", request);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        string body = await response.Content.ReadAsStringAsync();
        Assert.Contains(duplicate == "email" ? "email" : "Username", body, StringComparison.OrdinalIgnoreCase);
        Assert.False(body.Contains(request.Password, StringComparison.Ordinal));
        await using var db = Environment.CreateDbContext();
        Assert.Equal(count, await db.Users.AsNoTracking().CountAsync());
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("username")]
    [InlineData("email")]
    [InlineData("both")]
    [InlineData("distinct")]
    public async Task Register_OnConcurrentNormalizedIdentity_ReturnsKnownConflictWithoutPartialAccount(string duplicate)
    {
        // Arrange
        await Environment.CreateActorAsync("User");
        var request = Registration();
        var alternate = Registration();
        if (duplicate is "username" or "both")
            alternate.UserName = request.UserName.ToUpperInvariant();
        if (duplicate is "email" or "both")
            alternate.Email = request.Email.ToUpperInvariant();
        using var leftClient = Environment.CreateClient();
        using var rightClient = Environment.CreateClient();
        var gate = new AsyncGate(2);
        int roleWrites = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<IdentityRole<long>>().Any(entry => entry.State == EntityState.Modified)
            && Interlocked.Increment(ref roleWrites) <= 2 ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var left = leftClient.PostAsJsonAsync("/api/auth/register", request);
        var right = rightClient.PostAsJsonAsync("/api/auth/register", alternate);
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
        var success = first.StatusCode == HttpStatusCode.Created ? first : second;
        var conflict = first.StatusCode == HttpStatusCode.Conflict ? first : second;
        Assert.Equal(HttpStatusCode.Created, success.StatusCode);
        await HttpAssert.ProblemAsync(conflict, HttpStatusCode.Conflict);
        string body = await conflict.Content.ReadAsStringAsync();
        string expected = duplicate switch
        {
            "email" => StringConstants.EmailAlreadyInUse,
            "distinct" => StringConstants.AccountChangedConcurrently,
            _ => StringConstants.UsernameAlreadyInUse
        };
        Assert.Contains(expected, body, StringComparison.Ordinal);
        foreach (string secret in new[] { request.Password, alternate.Password, "ConcurrencyStamp", "EmailIndex", "UserNameIndex", "Npgsql", "DbUpdate" })
            Assert.DoesNotContain(secret, body, StringComparison.Ordinal);
        Assert.Contains(Environment.Logs.Entries, entry => entry.Exception is DbUpdateConcurrencyException
            && entry.Exception.StackTrace is not null);
        Assert.Equal(2, roleWrites);
        var winner = first.StatusCode == HttpStatusCode.Created ? request : alternate;
        var loser = first.StatusCode == HttpStatusCode.Conflict ? request : alternate;
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.Users.CountAsync());
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.UserName == winner.UserName);
        Assert.Equal(winner.Email, user.Email);
        Assert.False(await db.Users.AnyAsync(x => x.UserName == loser.UserName && x.Email == loser.Email));
        Assert.Equal(user.Id, (await db.RefreshTokens.AsNoTracking().SingleAsync()).UserId);
        Assert.Equal(2, await db.UserRoles.CountAsync());
        Assert.Equal("User", await db.UserRoles.Where(x => x.UserId == user.Id)
            .Join(db.Roles, membership => membership.RoleId, role => role.Id, (_, role) => role.Name).SingleAsync());
    }

    [Theory]
    [InlineData("short", false)]
    [InlineData("minimum", true)]
    [InlineData("maximum", true)]
    [InlineData("long", false)]
    [InlineData("uppercase", false)]
    [InlineData("lowercase", false)]
    [InlineData("digit", false)]
    [InlineData("special", false)]
    [InlineData("nul", false)]
    public async Task Register_OnPasswordPolicy_AppliesLengthAndEachStrengthRule(string category, bool valid)
    {
        // Arrange
        using var client = Environment.CreateClient();
        var request = Registration();
        request.Password = Password(category);

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/register", request);

        // Assert
        await using var db = Environment.CreateDbContext();
        if (!valid)
        {
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
            Assert.False(await db.Users.AsNoTracking().AnyAsync(x => x.UserName == request.UserName));
            Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
            return;
        }
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = request.UserName, Password = request.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var changedTail = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = request.UserName,
            Password = request.Password[..^1] + "z"
        });
        await HttpAssert.ProblemAsync(changedTail, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("case", HttpStatusCode.OK)]
    [InlineData("email", HttpStatusCode.Unauthorized)]
    [InlineData("wrong", HttpStatusCode.Unauthorized)]
    public async Task Login_OnUsernameProof_UsesNormalizationWithoutEmailFallback(string category, HttpStatusCode status)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();
        var request = new LoginRequest
        {
            UserName = category == "email" ? actor.Email : actor.UserName.ToUpperInvariant(),
            Password = category == "wrong" ? Password("minimum") : actor.Password
        };

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", request);

        // Assert
        Assert.Equal(status, response.StatusCode);
        if (status == HttpStatusCode.OK)
        {
            Assert.True(response.Headers.Contains("Set-Cookie"));
            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
            Assert.NotNull(auth);
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken);
            Assert.Equal(actor.Id.ToString(CultureInfo.InvariantCulture), jwt.Subject);
        }
        else
        {
            await HttpAssert.ProblemAsync(response, status);
        }
        await using var db = Environment.CreateDbContext();
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(category == "wrong" ? 1 : 0, user.AccessFailedCount);
        Assert.Equal(status == HttpStatusCode.OK ? 1 : 0, await db.RefreshTokens.CountAsync(x => x.UserId == actor.Id));
    }

    [Theory]
    [InlineData("save")]
    [InlineData("commit")]
    public async Task Login_OnCredentialPersistenceFailure_PreservesCommittedFailedCount(string failure)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();
        using var wrong = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = Password("minimum")
        });
        await HttpAssert.ProblemAsync(wrong, HttpStatusCode.Unauthorized);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(1, before.AccessFailedCount);
        bool saveReached = false;
        _save.BeforeSave = db =>
        {
            if (failure == "save" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Added))
            {
                saveReached = true;
                throw new InvalidOperationException("injected-login-credential-failure");
            }
            return Task.CompletedTask;
        };
        _commit.Fail = failure == "commit";

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });
        _save.BeforeSave = null;
        _commit.Fail = false;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal(failure == "save", saveReached);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("injected-", body, StringComparison.Ordinal);
        string failureMarker = failure == "save" ? "injected-login-credential-failure" : "injected-commit-failure";
        Assert.Contains(Environment.Logs.Entries, x => x.Exception?.Message == failureMarker
            && x.Exception.StackTrace is not null
            && x.Category.EndsWith("ExceptionHandlingMiddleware", StringComparison.Ordinal));
        await using var db = Environment.CreateDbContext();
        var stored = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(before.AccessFailedCount, stored.AccessFailedCount);
        Assert.Equal(before.LockoutEnd, stored.LockoutEnd);
        Assert.True(before.ConcurrencyStamp == stored.ConcurrencyStamp);
        Assert.True(before.SecurityStamp == stored.SecurityStamp);
        Assert.True(before.PasswordHash == stored.PasswordHash);
        Assert.Empty(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        using var retry = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.True(retry.Headers.Contains("Set-Cookie"));
        var auth = await retry.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        await using var verify = Environment.CreateDbContext();
        Assert.Equal(0, (await verify.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).AccessFailedCount);
        Assert.Equal(Hash(auth.RefreshToken), (await verify.RefreshTokens.AsNoTracking()
            .SingleAsync(x => x.UserId == actor.Id)).Token);
    }

    [Fact]
    public async Task Login_OnIdentityResetFailure_DoesNotIssueCredentials()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();
        using var wrong = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = Password("minimum")
        });
        await HttpAssert.ProblemAsync(wrong, HttpStatusCode.Unauthorized);
        bool resetReached = false;
        _save.BeforeSave = db =>
        {
            if (db.ChangeTracker.Entries<User>().Any(x => x.Entity.Id == actor.Id
                && x.State == EntityState.Modified && x.Entity.AccessFailedCount == 0))
            {
                resetReached = true;
                throw new DbUpdateConcurrencyException("injected-login-reset-failure");
            }
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.True(resetReached);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Contains(StringConstants.InvalidUsernameOrPassword, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(1, (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).AccessFailedCount);
        Assert.Empty(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
    }

    [Fact]
    public async Task Login_OnFiveWrongPasswords_PersistsFifteenMinuteLockoutAndRestrictsDisclosure()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();
        var before = DateTimeOffset.UtcNow;

        // Act
        for (int attempt = 1; attempt <= 5; attempt++)
        {
            using var failure = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = Password("minimum") });
            await HttpAssert.ProblemAsync(failure, HttpStatusCode.Unauthorized);
            await using var checkpoint = Environment.CreateDbContext();
            var user = await checkpoint.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.Equal(attempt == 5 ? 0 : attempt, user.AccessFailedCount);
        }
        using var wrong = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = Password("minimum") });
        using var correct = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = actor.Password });

        // Assert
        await HttpAssert.ProblemAsync(wrong, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(correct, HttpStatusCode.Unauthorized);
        Assert.DoesNotContain("locked", await wrong.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("locked", await correct.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.NotNull(stored.LockoutEnd);
        Assert.InRange(stored.LockoutEnd.Value, before.AddMinutes(15), DateTimeOffset.UtcNow.AddMinutes(15));
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Login_OnTwoFactorRequired_DoesNotIssueApiCredentials()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture));
            Assert.NotNull(user);
            user.EmailConfirmed = true;
            Assert.True((await manager.UpdateAsync(user)).Succeeded);
            Assert.True((await manager.SetTwoFactorEnabledAsync(user, true)).Succeeded);
            Assert.NotEmpty(await manager.GetValidTwoFactorProvidersAsync(user));
        });
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = actor.Password });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("short")]
    [InlineData("long")]
    [InlineData("nul")]
    public async Task Login_OnInvalidPasswordLengthOrNul_DoesNotWriteFailedCounter(string category)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = Password(category) });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(0, (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).AccessFailedCount);
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("revoke")]
    [InlineData("change-password")]
    public async Task AuthenticatedAction_OnAnonymousRequest_ReturnsChallenge(string action)
    {
        // Arrange
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/" + action, new RefreshTokenRequest { RefreshToken = "invalid" });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }

    internal static RegisterRequest Registration() => new()
    {
        UserName = "registered_" + Guid.NewGuid().ToString("N"),
        Email = Guid.NewGuid().ToString("N") + "@example.test",
        Password = "Aa1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16))
    };

    internal static string Password(string category) => category switch
    {
        "short" => "Aa1!aaa",
        "minimum" => "Aa1!aaaa",
        "maximum" => "Aa1!" + new string('a', 124),
        "long" => "Aa1!" + new string('a', 125),
        "uppercase" => "aa1!aaaa",
        "lowercase" => "AA1!AAAA",
        "digit" => "Aa!!aaaa",
        "special" => "Aa11aaaa",
        "nul" => "Aa1!aa\0a",
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };

    internal static string Hash(string raw) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
}
