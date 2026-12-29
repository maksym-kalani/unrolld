using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Unrolld.IntegrationTests.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class DeletionTests : IntegrationTestBase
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
    [InlineData("User", false)]
    [InlineData("Moderator", false)]
    [InlineData("User", true)]
    [InlineData("Moderator", true)]
    public async Task Delete_OnEligibleAccount_RemovesUsableCredentialsAndPreservesResourceContent(string role, bool self)
    {
        // Arrange
        string[] roles = role == "User" ? ["User"] : ["Moderator", "User"];
        var target = await Environment.CreateActorAsync(roles);
        var auth = await Environment.LoginAsync(target);
        var secondAuth = await Environment.LoginAsync(target);
        string recoveryProof = await RecoveryTests.ResetTokenAsync(Environment, target);
        var other = await Environment.CreateActorAsync("User");
        var otherAuth = await Environment.LoginAsync(other);
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var owner = Environment.CreateBearerClient(auth);
        using var anonymous = Environment.CreateClient();
        using var rotation = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
        var replacementCredential = Assert.IsType<AuthResponse>(await rotation.Content.ReadFromJsonAsync<AuthResponse>());
        string rotatedHash = AccountAccessTests.Hash(auth.RefreshToken);
        string? previousStamp;
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            previousStamp = user.SecurityStamp;
            user.EmailConfirmed = true;
            user.PhoneNumber = "+10000000000";
            user.PhoneNumberConfirmed = true;
            user.TwoFactorEnabled = true;
            user.AccessFailedCount = 2;
            arrange.UserClaims.Add(new AppUserClaim { UserId = target.Id, ClaimType = "fixture", ClaimValue = "private" });
            arrange.UserLogins.Add(new IdentityUserLogin<long> { UserId = target.Id, LoginProvider = "fixture", ProviderKey = "private" });
            arrange.UserTokens.AddRange(
                new IdentityUserToken<long> { UserId = target.Id, LoginProvider = "[AspNetUserStore]", Name = "AuthenticatorKey", Value = "fixture-key" },
                new IdentityUserToken<long> { UserId = target.Id, LoginProvider = "[AspNetUserStore]", Name = "RecoveryCodes", Value = "fixture-code" },
                new IdentityUserToken<long> { UserId = other.Id, LoginProvider = "fixture", Name = "other", Value = "fixture-other" });
            arrange.Games.Add(new Game { Name = "retained", Description = "unchanged resource content", CreatedAt = DateTime.UtcNow });
            arrange.UserProfileLinks.Add(new UserProfileLink
            {
                UserId = target.Id,
                Label = "Profile",
                Url = "https://example.test",
                Position = 0
            });
            arrange.UserBans.Add(new UserBan { UserId = target.Id, Reason = "unchanged moderation text", BannedAt = DateTime.UtcNow.AddDays(-2), BannedUntil = DateTime.UtcNow.AddDays(-1) });
            var expiresAt = DateTime.UtcNow.AddHours(1);
            arrange.PendingEmails.AddRange(
                new PendingEmail { RecipientId = target.Id, ProtectedToken = "pending-target", ExpiresAt = expiresAt },
                new PendingEmail { RecipientId = other.Id, ProtectedToken = "pending-other", ExpiresAt = expiresAt });
            await arrange.SaveChangesAsync();
        }

        // Act
        using var response = self
            ? await owner.DeleteAsync($"/api/users/me?userId={other.Id}")
            : await admin.DeleteAsync($"/api/users/{target.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        string? replacement;
        await using (var db = Environment.CreateDbContext())
        {
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
            Assert.NotNull(user.DeletedAt);
            replacement = user.UserName;
            Assert.Matches("^deleted-user-[a-z0-9]{8}$", replacement!);
            Assert.Equal(replacement!.ToUpperInvariant(), user.NormalizedUserName);
            Assert.Null(user.Email);
            Assert.Null(user.NormalizedEmail);
            Assert.False(user.EmailConfirmed);
            Assert.NotEqual(previousStamp, user.SecurityStamp);
            Assert.Null(user.PasswordHash);
            Assert.Null(user.PhoneNumber);
            Assert.False(user.PhoneNumberConfirmed);
            Assert.False(user.TwoFactorEnabled);
            Assert.Equal(0, user.AccessFailedCount);
            Assert.True(user.LockoutEnabled);
            Assert.NotNull(user.LockoutEnd);
            Assert.Empty(await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync());
            Assert.False(await db.UserClaims.AnyAsync(x => x.UserId == target.Id));
            Assert.False(await db.UserLogins.AnyAsync(x => x.UserId == target.Id));
            Assert.Equal(other.Id, await db.UserTokens.Select(item => item.UserId).SingleAsync());
            Assert.Empty(await db.UserProfileLinks.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync());
            Assert.Equal(other.Id, await db.PendingEmails.Select(item => item.RecipientId).SingleAsync());
            var credentials = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync();
            Assert.Equal(3, credentials.Count);
            Assert.True(credentials.Select(x => x.Token).ToHashSet().SetEquals(
                new[] { rotatedHash, AccountAccessTests.Hash(replacementCredential.RefreshToken), AccountAccessTests.Hash(secondAuth.RefreshToken) }));
            Assert.All(credentials, token =>
            {
                Assert.NotNull(token.RevokedAt);
                Assert.Equal(token.Token == rotatedHash ? RevokeReason.Rotated : RevokeReason.SecurityRevocation, token.RevokeReason);
            });
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == other.Id)).RevokedAt);
            var game = await db.Games.AsNoTracking().SingleAsync();
            Assert.Equal("retained", game.Name);
            Assert.Equal("unchanged resource content", game.Description);
            Assert.Equal("unchanged moderation text", (await db.UserBans.AsNoTracking().SingleAsync()).Reason);
        }
        foreach (var credential in new[] { auth, replacementCredential, secondAuth })
        {
            using var oldClient = Environment.CreateBearerClient(credential);
            using var bearer = await oldClient.GetAsync("/api/games");
            await HttpAssert.ProblemAsync(bearer, HttpStatusCode.Unauthorized);
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = credential.RefreshToken });
            await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        }
        using var otherBearer = Environment.CreateBearerClient(otherAuth);
        using var otherRead = await otherBearer.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, otherRead.StatusCode);
        using var login = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = target.UserName, Password = target.Password });
        await HttpAssert.ProblemAsync(login, HttpStatusCode.Unauthorized);
        using var reset = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = target.Email,
            Token = recoveryProof,
            NewPassword = AccountAccessTests.Password("minimum")
        });
        await HttpAssert.ProblemAsync(reset, HttpStatusCode.BadRequest);
        using var repeated = await admin.DeleteAsync("/api/users/" + target.Id);
        await HttpAssert.ProblemAsync(repeated, HttpStatusCode.Conflict);
        await using var final = Environment.CreateDbContext();
        Assert.Equal(replacement, await final.Users.Where(user => user.Id == target.Id).Select(user => user.UserName).SingleAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delete_OnAdminMembership_DeniesBothRoutesWithoutChangingAccount(bool mixedRoles)
    {
        string[] roles = mixedRoles ? ["Admin", "Moderator", "User"] : ["Admin"];
        var actor = await Environment.CreateActorAsync(roles);
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);

        using var self = await owner.DeleteAsync("/api/users/me");
        using var other = await admin.DeleteAsync($"/api/users/{actor.Id}");

        await HttpAssert.ProblemAsync(self, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(other, HttpStatusCode.Forbidden);
        await AssertUnchangedAsync(actor, before, roles.Length);
    }

    [Fact]
    public async Task Delete_OnBannedAccount_PreservesBanAndRejectsLaterModerationWrites()
    {
        var target = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(target));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using (var setup = Environment.CreateDbContext())
        {
            setup.UserBans.Add(new UserBan { UserId = target.Id, Reason = "original", BannedAt = DateTime.UnixEpoch });
            await setup.SaveChangesAsync();
        }

        using var self = await owner.DeleteAsync("/api/users/me");
        await HttpAssert.ProblemAsync(self, HttpStatusCode.Unauthorized);
        using var deletion = await admin.DeleteAsync($"/api/users/{target.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        using var ban = await admin.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "new" });
        using var lift = await admin.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = target.Id });
        await HttpAssert.ProblemAsync(ban, HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(lift, HttpStatusCode.Conflict);
        var page = await admin.GetFromJsonAsync<PagedResponse<UserBanResponse>>($"/api/bans?UserId={target.Id}");

        var item = Assert.Single(Assert.IsType<PagedResponse<UserBanResponse>>(page).Items);
        Assert.Equal(target.Id, item.UserId);
        Assert.Equal(string.Empty, item.UserEmail);
        Assert.Equal("original", item.Reason);
        Assert.True(item.IsActive);
        Assert.Null(item.UnbannedAt);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("User", HttpStatusCode.Forbidden)]
    [InlineData("Moderator", HttpStatusCode.Forbidden)]
    [InlineData("", HttpStatusCode.Forbidden)]
    public async Task Delete_OnInsufficientRole_DeniesWithoutChangingTarget(string? role, HttpStatusCode expected)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateRoleClientAsync(role);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);

        // Act
        using var response = await client.DeleteAsync("/api/users/" + target.Id);

        // Assert
        await HttpAssert.ProblemAsync(response, expected);
        await AssertUnchangedAsync(target, before);
    }

    [Fact]
    public async Task Delete_OnMissingTarget_ReturnsNotFoundWithoutWrites()
    {
        // Arrange
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var baseline = Environment.CreateDbContext();
        int count = await baseline.Users.CountAsync();

        // Act
        using var response = await admin.DeleteAsync("/api/users/" + 268L);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(count, await db.Users.AsNoTracking().CountAsync());
    }

    [Theory]
    [InlineData("identity")]
    [InlineData("credential")]
    [InlineData("commit")]
    [InlineData("collision")]
    public async Task Delete_OnMultiwriteFailure_RollsBackEarlierIdentityAndCredentialChanges(string failure)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(target);
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        _save.BeforeSave = db =>
        {
            bool marker = db.ChangeTracker.Entries<User>().Any(x => x.Entity.DeletedAt is not null);
            bool credential = failure == "credential" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Modified);
            if (marker && failure == "collision")
                throw new DbUpdateException("fixture-write", new PostgresException("fixture-index", "ERROR", "ERROR",
                    PostgresErrorCodes.UniqueViolation, constraintName: "UserNameIndex"));
            if ((marker && failure == "identity") || credential)
                throw new InvalidOperationException("injected-deletion-write-failure");
            return Task.CompletedTask;
        };
        _commit.Fail = failure == "commit";

        // Act
        using var response = await admin.DeleteAsync("/api/users/" + target.Id);
        _save.BeforeSave = null;
        _commit.Fail = false;

        // Assert
        await HttpAssert.ProblemAsync(response, failure == "collision" ? HttpStatusCode.Conflict : HttpStatusCode.InternalServerError);
        await AssertUnchangedAsync(target, before);
        await using var db = Environment.CreateDbContext();
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == target.Id)).RevokedAt);
        using var oldClient = Environment.CreateBearerClient(auth);
        using var read = await oldClient.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    private async Task AssertUnchangedAsync(TestActor actor, User before, int roleCount = 1)
    {
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(before.UserName, after.UserName);
        Assert.Equal(before.NormalizedUserName, after.NormalizedUserName);
        Assert.Equal(before.Email, after.Email);
        Assert.Equal(before.NormalizedEmail, after.NormalizedEmail);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Null(after.DeletedAt);
        Assert.Equal(roleCount, await db.UserRoles.CountAsync(x => x.UserId == actor.Id));
    }
}
