using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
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
    [InlineData("User")]
    [InlineData("Moderator")]
    public async Task Delete_OnEligibleAdminTarget_RemovesUsableCredentialsAndPreservesResourceContent(string role)
    {
        // Arrange
        string[] roles = role == "User" ? ["User"] : ["Moderator", "User"];
        var target = await Environment.CreateActorAsync(roles);
        var auth = await Environment.LoginAsync(target);
        var secondAuth = await Environment.LoginAsync(target);
        var other = await Environment.CreateActorAsync("User");
        var otherAuth = await Environment.LoginAsync(other);
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.PhoneNumber = "+10000000000";
            user.PhoneNumberConfirmed = true;
            user.TwoFactorEnabled = true;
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
        using var response = await admin.DeleteAsync("/api/users/" + target.Id);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using (var db = Environment.CreateDbContext())
        {
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
            Assert.NotNull(user.DeletedAt);
            Assert.Null(user.PasswordHash);
            Assert.Null(user.PhoneNumber);
            Assert.False(user.PhoneNumberConfirmed);
            Assert.False(user.TwoFactorEnabled);
            Assert.True(user.LockoutEnabled);
            Assert.NotNull(user.LockoutEnd);
            Assert.Empty(await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync());
            Assert.Empty(await db.UserProfileLinks.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync());
            Assert.Equal(other.Id, await db.PendingEmails.Select(item => item.RecipientId).SingleAsync());
            var credentials = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync();
            Assert.Equal(2, credentials.Count);
            Assert.True(credentials.Select(x => x.Token).ToHashSet().SetEquals(
                new[] { AccountAccessTests.Hash(auth.RefreshToken), AccountAccessTests.Hash(secondAuth.RefreshToken) }));
            Assert.All(credentials, token =>
            {
                Assert.NotNull(token.RevokedAt);
                Assert.Equal(RevokeReason.SecurityRevocation, token.RevokeReason);
            });
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == other.Id)).RevokedAt);
            var game = await db.Games.AsNoTracking().SingleAsync();
            Assert.Equal("retained", game.Name);
            Assert.Equal("unchanged resource content", game.Description);
            Assert.Equal("unchanged moderation text", (await db.UserBans.AsNoTracking().SingleAsync()).Reason);
        }
        using var anonymous = Environment.CreateClient();
        foreach (var credential in new[] { auth, secondAuth })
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
        using var repeated = await admin.DeleteAsync("/api/users/" + target.Id);
        await HttpAssert.ProblemAsync(repeated, HttpStatusCode.Conflict);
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
        if (failure == "collision")
        {
            var collision = await Environment.CreateActorAsync("User");
            await Environment.WithIdentityAsync(async manager =>
            {
                var user = await manager.FindByIdAsync(collision.Id.ToString(CultureInfo.InvariantCulture));
                Assert.NotNull(user);
                Assert.True((await manager.SetUserNameAsync(user, "deleted-user-" + target.Id)).Succeeded);
            });
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        _save.BeforeSave = db =>
        {
            bool identity = failure == "identity" && db.ChangeTracker.Entries<User>().Any(x => x.Entity.DeletedAt is not null);
            bool credential = failure == "credential" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Modified);
            if (identity || credential)
                throw new InvalidOperationException("injected-deletion-write-failure");
            return Task.CompletedTask;
        };
        _commit.Fail = failure == "commit";

        // Act
        using var response = await admin.DeleteAsync("/api/users/" + target.Id);
        _save.BeforeSave = null;
        _commit.Fail = false;

        // Assert
        await HttpAssert.ProblemAsync(response, failure == "collision" ? HttpStatusCode.BadRequest : HttpStatusCode.InternalServerError);
        await AssertUnchangedAsync(target, before);
        await using var db = Environment.CreateDbContext();
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == target.Id)).RevokedAt);
        using var oldClient = Environment.CreateBearerClient(auth);
        using var read = await oldClient.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    private async Task AssertUnchangedAsync(TestActor actor, User before)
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
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
    }
}
