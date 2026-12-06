using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Unrolld.Business.Models.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class RecoveryTests : IntegrationTestBase
{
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
        Assert.Single(Environment.Logs.Entries, x => x.Category.EndsWith("ConsoleNotificationService", StringComparison.Ordinal));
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
            using var read = await oldBearer.GetAsync("/api/game-systems");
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
        using var otherRead = await otherBearer.GetAsync("/api/game-systems");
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
        using var beforeReset = await bearer.GetAsync("/api/game-systems");
        using var reset = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = AccountAccessTests.Password("minimum")
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, beforeReset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        using var afterReset = await bearer.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(afterReset, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.NotNull((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }

    internal static async Task<string> ResetTokenAsync(IntegrationEnvironment environment, TestActor actor)
    {
        string? proof = null;
        await environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            proof = await manager.GeneratePasswordResetTokenAsync(user);
        });
        return proof ?? throw new InvalidOperationException("Reset token generation failed.");
    }

    private async Task<Unrolld.Data.Entities.AppUser> ReadUserAsync(string id)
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

    [Theory]
    [InlineData("minimum")]
    [InlineData("uppercase")]
    [InlineData("lowercase")]
    [InlineData("digit")]
    [InlineData("special")]
    public async Task ResetPassword_OnExpiredRealProviderProof_RejectsWithoutWrites(string category)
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
            NewPassword = AccountAccessTests.Password(category)
        });
        using var missing = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = "missing@example.test",
            Token = proof,
            NewPassword = AccountAccessTests.Password(category)
        });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(missing, HttpStatusCode.BadRequest);
        using var actual = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        using var expected = System.Text.Json.JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
        Assert.Equal(expected.RootElement.GetProperty("title").GetString(), actual.RootElement.GetProperty("title").GetString());
        bool actualHasErrors = actual.RootElement.TryGetProperty("errors", out var actualErrors);
        bool expectedHasErrors = expected.RootElement.TryGetProperty("errors", out var expectedErrors);
        Assert.Equal(category != "minimum", actualHasErrors);
        Assert.Equal(expectedHasErrors, actualHasErrors);
        if (actualHasErrors)
            Assert.Equal(expectedErrors.GetRawText(), actualErrors.GetRawText());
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
        using var before = await client.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        var expiry = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken).ValidTo;
        await Task.Delay(expiry - DateTime.UtcNow + TimeSpan.FromMilliseconds(100));

        // Act
        using var response = await client.GetAsync("/api/game-systems");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }
}
