using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class AccountAccessTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();
    private readonly QueryProbe _query = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_query);
    }

    [Fact]
    public async Task Register_OnValidInput_PersistsIdentityMembershipAndHashedCredentials()
    {
        // Arrange
        using var client = Environment.CreateClient();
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
        Assert.Equal(user.Id, jwt.Subject);
        Assert.Equal(user.Email, jwt.Claims.Single(x => x.Type == "email").Value);
        Assert.Equal(user.UserName, jwt.Claims.Single(x => x.Type == "username").Value);
        Assert.True(jwt.Claims.Single(x => x.Type == "stamp").Value == user.SecurityStamp);
        Assert.False(string.IsNullOrWhiteSpace(jwt.Id));
        Assert.Contains(jwt.Claims, x => x.Type == ClaimTypes.Role && x.Value == "User");
        Assert.InRange(jwt.ValidTo, before.AddMinutes(15).AddSeconds(-1), DateTime.UtcNow.AddMinutes(15));
        Assert.InRange(auth.ExpiresAt, before.AddMinutes(15).AddSeconds(-1), DateTime.UtcNow.AddMinutes(15));
        using var bearer = Environment.CreateBearerClient(auth);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest
        {
            RefreshToken = auth.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var renewed = await refresh.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(renewed);
        Assert.NotEqual(auth.RefreshToken, renewed.RefreshToken);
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
    [InlineData("username", false, false)]
    [InlineData("email", false, false)]
    [InlineData("both", false, false)]
    [InlineData("both", true, false)]
    [InlineData("email", false, true)]
    public async Task Register_OnConcurrentNormalizedIdentity_MapsDistinctUniqueConflict(
        string duplicate, bool emailIndexFirst, bool failLookup)
    {
        // Arrange
        if (emailIndexFirst)
        {
            await using var schema = Environment.CreateDbContext();
            MigrationOperation[] operations =
            [
                new DropIndexOperation { Name = "UserNameIndex", Table = "AspNetUsers" },
                new CreateIndexOperation
                {
                    Name = "UserNameIndex", Table = "AspNetUsers", Columns = ["NormalizedUserName"], IsUnique = true
                }
            ];
            var commands = schema.GetService<IMigrationsSqlGenerator>().Generate(operations);
            await schema.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(
                commands, schema.GetService<IRelationalConnection>());
        }
        var request = Registration();
        var alternate = Registration();
        if (duplicate is "username" or "both")
            alternate.UserName = request.UserName.ToUpperInvariant();
        if (duplicate is "email" or "both")
            alternate.Email = request.Email.ToUpperInvariant();
        using var leftClient = Environment.CreateClient();
        using var rightClient = Environment.CreateClient();
        var gate = new AsyncGate(2);
        int arrivals = 0;
        int fallbackLookups = 0;
        _query.BeforeCommand = command =>
        {
            if (failLookup && command.CommandText.Contains("SELECT EXISTS", StringComparison.Ordinal) &&
                command.CommandText.Contains("NormalizedUserName", StringComparison.Ordinal))
            {
                Assert.Null(command.Transaction);
                Interlocked.Increment(ref fallbackLookups);
                throw new DbUpdateConcurrencyException("injected-registration-fallback-failure");
            }
            return Task.CompletedTask;
        };
        _save.BeforeSave = db =>
        {
            if (!db.ChangeTracker.Entries<AppUser>().Any(x => x.State == EntityState.Added))
                return Task.CompletedTask;
            Interlocked.Increment(ref arrivals);
            return gate.EnterAsync();
        };

        // Act
        var left = leftClient.PostAsJsonAsync("/api/auth/register", request);
        var right = rightClient.PostAsJsonAsync("/api/auth/register", alternate);
        try
        {
            await gate.Arrived;
            Assert.Equal(2, Volatile.Read(ref arrivals));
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
        Assert.Equal(2, Volatile.Read(ref arrivals));
        Assert.Equal(failLookup ? 1 : 0, Volatile.Read(ref fallbackLookups));
        string body = await conflict.Content.ReadAsStringAsync();
        Assert.Contains(duplicate == "email" ? "Email is already in use." : "Username is already in use.", body, StringComparison.Ordinal);
        Assert.DoesNotContain("23505", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Index", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
        Assert.Contains(Environment.Logs.Entries, entry => entry.Exception is ConflictException
        {
            InnerException: DbUpdateException
            {
                InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } provider
            }
        } && provider.ConstraintName == (duplicate == "email" || emailIndexFirst ? "EmailIndex" : "UserNameIndex"));
        await using var db = Environment.CreateDbContext();
        string normalizedName = request.UserName.ToUpperInvariant();
        string normalizedEmail = request.Email.ToUpperInvariant();
        var user = duplicate == "email"
            ? await db.Users.AsNoTracking().SingleAsync(x => x.NormalizedEmail == normalizedEmail)
            : await db.Users.AsNoTracking().SingleAsync(x => x.NormalizedUserName == normalizedName);
        Assert.Equal(2, await db.Users.CountAsync());
        Assert.Equal(2, await db.UserRoles.CountAsync());
        Assert.Single(await db.RefreshTokens.AsNoTracking().ToListAsync());
        Assert.Single(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == user.Id).ToListAsync());
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == user.Id).ToListAsync());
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
            Assert.Equal(actor.Id, jwt.Subject);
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
    [InlineData("User")]
    [InlineData("Admin")]
    public async Task Login_OnFiveWrongPasswords_PersistsFifteenMinuteLockoutAndRestrictsDisclosure(string role)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(role);
        if (role == AppRoles.Admin)
        {
            await using var arrange = Environment.CreateDbContext();
            var seeded = await arrange.Users.SingleAsync(x => x.Id != actor.Id);
            seeded.PasswordHash = null;
            await arrange.SaveChangesAsync();
        }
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
            var user = await manager.FindByIdAsync(actor.Id);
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
