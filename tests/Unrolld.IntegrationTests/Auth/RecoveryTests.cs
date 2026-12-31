using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class RecoveryTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();
    private readonly CommitProbe _commit = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_commit);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("revocation")]
    [InlineData("counter")]
    [InlineData("lockout")]
    [InlineData("commit")]
    public async Task ResetPassword_OnLockedAccountAndRequiredWriteOutcome_CommitsAllOrRollsBack(string outcome)
    {
        var sender = new CapturingResetTokenSender();
        Environment.ConfigureServices = services => services.Replace(ServiceDescriptor.Singleton<IPasswordResetTokenSender>(sender));
        await Environment.RestartAsync();
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture));
            Assert.NotNull(user);
            Assert.True((await manager.AccessFailedAsync(user)).Succeeded);
            Assert.True((await manager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(15))).Succeeded);
        });
        var before = await ReadUserAsync(actor.Id);
        Assert.Equal(1, before.AccessFailedCount);
        Assert.True(before.LockoutEnd > DateTimeOffset.UtcNow);
        using var client = Environment.CreateClient();
        using var forgot = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = actor.Email });
        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        Assert.True(!string.IsNullOrEmpty(sender.Token), "Recovery must provide a real provider token to the test-only sender.");
        bool faultReached = false;
        _save.BeforeSave = db =>
        {
            bool revocation = db.ChangeTracker.Entries<RefreshToken>().Any(entry => entry.State == EntityState.Modified);
            var user = db.ChangeTracker.Entries<User>().SingleOrDefault()?.Entity;
            bool counter = user is not null && user.AccessFailedCount == 0 && user.LockoutEnd is not null;
            bool lockout = user is not null && user.AccessFailedCount == 0 && user.LockoutEnd is null;
            if ((outcome == "revocation" && revocation) || (outcome == "counter" && counter) || (outcome == "lockout" && lockout))
            {
                Assert.NotNull(user);
                Assert.False(before.PasswordHash == user.PasswordHash);
                Assert.False(before.SecurityStamp == user.SecurityStamp);
                faultReached = true;
                if (outcome != "revocation")
                    throw new DbUpdateConcurrencyException("injected-reset-state-failure");
                throw new DbUpdateException("injected-reset-revocation-failure");
            }
            return Task.CompletedTask;
        };
        _commit.Fail = outcome == "commit";
        var request = new ResetPasswordRequest { Email = actor.Email, Token = sender.Token, NewPassword = "ReplacementPassword1!" };

        using var response = await client.PostAsJsonAsync("/api/auth/reset-password", request);
        _save.BeforeSave = null;
        _commit.Fail = false;

        Assert.Equal(outcome is "revocation" or "counter" or "lockout", faultReached);
        var after = await ReadUserAsync(actor.Id);
        await using var db = Environment.CreateDbContext();
        var stored = await db.RefreshTokens.AsNoTracking().SingleAsync(token => token.UserId == actor.Id);
        if (outcome == "success")
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync());
            Assert.False(before.PasswordHash == after.PasswordHash);
            Assert.False(before.SecurityStamp == after.SecurityStamp);
            Assert.Equal(0, after.AccessFailedCount);
            Assert.Null(after.LockoutEnd);
            Assert.NotNull(stored.RevokedAt);
            Assert.Equal(RevokeReason.SecurityRevocation, stored.RevokeReason);
            using var reused = await client.PostAsJsonAsync("/api/auth/reset-password", request);
            await HttpAssert.ProblemAsync(reused, HttpStatusCode.BadRequest);
            using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = request.NewPassword });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            return;
        }
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Null(stored.RevokedAt);
        Assert.Null(stored.RevokeReason);
        Assert.True(stored.Token == AccountAccessTests.Hash(auth.RefreshToken));
        using var retry = await client.PostAsJsonAsync("/api/auth/reset-password", request);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResetPassword_OnIndependentRestrictionWithValidProof_DeniesWithoutChangingAccount(bool deleted)
    {
        var actor = await Environment.CreateActorAsync("User");
        await Environment.LoginAsync(actor);
        var proof = await ResetTokenAsync(Environment, actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(user => user.Id == actor.Id);
            user.AccessFailedCount = 1;
            if (deleted)
                user.DeletedAt = DateTime.UtcNow;
            else
                arrange.UserBans.Add(new UserBan { UserId = actor.Id, BannedAt = DateTime.UtcNow, Reason = "synthetic-restriction" });
            await arrange.SaveChangesAsync();
        }
        var before = await ReadUserAsync(actor.Id);
        Assert.Null(before.LockoutEnd);
        using var client = Environment.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = "ReplacementPassword1!"
        });

        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        using var denied = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        using var missing = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = "missing@example.test",
            Token = proof,
            NewPassword = "ReplacementPassword1!"
        });
        await HttpAssert.ProblemAsync(missing, HttpStatusCode.BadRequest);
        using var missingProblem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
        Assert.True(denied.RootElement.GetProperty("detail").GetString() == missingProblem.RootElement.GetProperty("detail").GetString());
        var after = await ReadUserAsync(actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(before.DeletedAt, after.DeletedAt);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(deleted ? 0 : 1, await db.UserBans.CountAsync(ban => ban.UserId == actor.Id && ban.UnbannedAt == null));
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(token => token.UserId == actor.Id)).RevokedAt);
    }

    [Theory]
    [InlineData("eligible")]
    [InlineData("invalid-token")]
    [InlineData("missing")]
    [InlineData("banned")]
    [InlineData("deleted")]
    public async Task ResetPassword_OnWeakPassword_ReturnsPolicyErrorsRegardlessOfAccountOrProof(string category)
    {
        var actor = await Environment.CreateActorAsync("User");
        var proof = await ResetTokenAsync(Environment, actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            if (category == "banned")
                arrange.UserBans.Add(new UserBan { UserId = actor.Id, BannedAt = DateTime.UtcNow, Reason = "synthetic-restriction" });
            if (category == "deleted")
                (await arrange.Users.SingleAsync(user => user.Id == actor.Id)).DeletedAt = DateTime.UtcNow;
            await arrange.SaveChangesAsync();
        }
        var before = await ReadUserAsync(actor.Id);
        using var client = Environment.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = category == "missing" ? "missing@example.test" : actor.Email,
            Token = category == "invalid-token" ? "synthetic-invalid-token" : proof,
            NewPassword = "lowercaseonly"
        });

        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = problem.RootElement.GetProperty("errors").GetProperty("request");
        Assert.Equal(3, errors.GetArrayLength());
        var after = await ReadUserAsync(actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
    }

    private sealed class CapturingResetTokenSender : IPasswordResetTokenSender
    {
        public string? Token { get; private set; }

        /// <inheritdoc />
        public Task SendPasswordResetTokenAsync(User recipient, string token, DateTime expiresAt, CancellationToken ct = default)
        {
            Token = token;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task ForgotPassword_OnEligibleOrMissingAccount_ReturnsSameEmptySuccess()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();

        // Act
        using var eligible = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = actor.Email.ToUpperInvariant() });
        using var missing = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = Guid.NewGuid().ToString("N") + "@example.test" });

        // Assert
        Assert.Equal(HttpStatusCode.OK, eligible.StatusCode);
        Assert.Equal(HttpStatusCode.OK, missing.StatusCode);
        Assert.Empty(await eligible.Content.ReadAsByteArrayAsync());
        Assert.Empty(await missing.Content.ReadAsByteArrayAsync());
        Assert.Single(Environment.Logs.Entries, x => x.Category.EndsWith("ConsolePasswordResetTokenSender", StringComparison.Ordinal));
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("invalid")]
    [InlineData("missing")]
    [InlineData("short")]
    [InlineData("long")]
    [InlineData("nul")]
    [InlineData("uppercase")]
    [InlineData("lowercase")]
    [InlineData("digit")]
    [InlineData("special")]
    public async Task ResetPassword_OnRealProofAndPasswordPolicy_ChangesOnlyEligibleValidProof(string category)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        bool valid = category == "valid";
        var secondAuth = valid ? await Environment.LoginAsync(actor) : null;
        var other = valid ? await Environment.CreateActorAsync("User") : null;
        var otherAuth = other is not null ? await Environment.LoginAsync(other) : null;
        string proof = await ResetTokenAsync(Environment, actor);
        var before = await ReadUserAsync(actor.Id);
        using var client = Environment.CreateClient();
        string newPassword = category is "valid" or "invalid" or "missing"
            ? AccountAccessTests.Password("maximum") : AccountAccessTests.Password(category);
        var request = new ResetPasswordRequest
        {
            Email = category == "missing" ? Guid.NewGuid().ToString("N") + "@example.test" : actor.Email.ToUpperInvariant(),
            Token = category == "invalid" ? proof + "invalid" : proof,
            NewPassword = newPassword
        };

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/reset-password", request);

        // Assert
        var after = await ReadUserAsync(actor.Id);
        if (!valid)
        {
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
            Assert.True(before.PasswordHash == after.PasswordHash);
            Assert.True(before.SecurityStamp == after.SecurityStamp);
            await using var db = Environment.CreateDbContext();
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
            return;
        }
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.False(before.PasswordHash == after.PasswordHash);
        Assert.False(before.SecurityStamp == after.SecurityStamp);
        Assert.NotNull(secondAuth);
        foreach (var credential in new[] { auth, secondAuth })
        {
            using var oldBearer = Environment.CreateBearerClient(credential);
            using var read = await oldBearer.GetAsync("/api/games");
            await HttpAssert.ProblemAsync(read, HttpStatusCode.Unauthorized);
            using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = credential.RefreshToken });
            await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        }
        await using (var db = Environment.CreateDbContext())
        {
            var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
            Assert.Equal(2, tokens.Count);
            Assert.True(tokens.Select(x => x.Token).ToHashSet().SetEquals(
                new[] { AccountAccessTests.Hash(auth.RefreshToken), AccountAccessTests.Hash(secondAuth.RefreshToken) }));
            Assert.All(tokens, token =>
            {
                Assert.NotNull(token.RevokedAt);
                Assert.Equal(Unrolld.Data.Entities.RevokeReason.SecurityRevocation, token.RevokeReason);
            });
            Assert.NotNull(other);
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == other.Id)).RevokedAt);
        }
        Assert.NotNull(otherAuth);
        using var otherBearer = Environment.CreateBearerClient(otherAuth);
        using var otherRead = await otherBearer.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, otherRead.StatusCode);
        using var reused = await client.PostAsJsonAsync("/api/auth/reset-password", request);
        await HttpAssert.ProblemAsync(reused, HttpStatusCode.BadRequest);
        var afterReuse = await ReadUserAsync(actor.Id);
        Assert.True(after.PasswordHash == afterReuse.PasswordHash);
        Assert.True(after.SecurityStamp == afterReuse.SecurityStamp);
        using var oldLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = actor.Password });
        await HttpAssert.ProblemAsync(oldLogin, HttpStatusCode.Unauthorized);
        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = newPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        await using var verification = Environment.CreateDbContext();
        foreach (var credential in new[] { auth, secondAuth })
            Assert.NotNull((await verification.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(credential.RefreshToken))).RevokedAt);
    }

    [Fact]
    public async Task ResetPassword_OnSameDatabaseAndKeyRestart_PreservesRealProofAndBearerUntilReset()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        string proof = await ResetTokenAsync(Environment, actor);
        var lifespan = Environment.Services.GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>().Value.TokenLifespan;
        Assert.Equal(TimeSpan.FromHours(1), lifespan);
        string keyDirectory = Environment.KeyDirectory;
        Assert.NotEmpty(Directory.GetFiles(keyDirectory, "key-*.xml"));
        await Environment.RestartAsync();
        using var bearer = Environment.CreateBearerClient(auth);
        using var anonymous = Environment.CreateClient();

        // Act
        using var beforeReset = await bearer.GetAsync("/api/games");
        using var reset = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = AccountAccessTests.Password("minimum")
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, beforeReset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        using var afterReset = await bearer.GetAsync("/api/games");
        await HttpAssert.ProblemAsync(afterReset, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.NotNull((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }

    internal static async Task<string> ResetTokenAsync(IntegrationEnvironment environment, TestActor actor)
    {
        string? proof = null;
        await environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture));
            Assert.NotNull(user);
            proof = await manager.GeneratePasswordResetTokenAsync(user);
        });
        return proof ?? throw new InvalidOperationException("Reset token generation failed.");
    }

    private async Task<Unrolld.Data.Entities.User> ReadUserAsync(long id)
    {
        await using var db = Environment.CreateDbContext();
        return await db.Users.AsNoTracking().SingleAsync(x => x.Id == id);
    }
}

public sealed class ResetExpiryTests : IntegrationTestBase
{
    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.ConfigureServices = services =>
        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromMilliseconds(1));

    [Fact]
    public async Task ResetPassword_OnExpiredRealProviderProof_RejectsWithoutWrites()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        await Task.Delay(TimeSpan.FromMilliseconds(20));
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = AccountAccessTests.Password("minimum")
        });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }
}

public sealed class AccessExpiryTests : IntegrationTestBase
{
    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Settings["Jwt:AccessTokenExpirationMinutes"] = "1";

    [Fact]
    public async Task Get_OnRealJwtAfterExpiry_RejectsWithZeroClockSkew()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateBearerClient(auth);
        using var before = await client.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        var expiry = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken).ValidTo;
        await Task.Delay(expiry - DateTime.UtcNow + TimeSpan.FromMilliseconds(100));

        // Act
        using var response = await client.GetAsync("/api/games");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }
}
