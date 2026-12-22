using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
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
            arrange.GameSystems.Add(new GameSystem { Id = Guid.NewGuid(), Name = "retained", Description = "unchanged resource content", CreatedAt = DateTime.UtcNow });
            arrange.UserBans.Add(new UserBan { Id = Guid.NewGuid(), UserId = target.Id, Reason = "unchanged moderation text", BannedAt = DateTime.UtcNow.AddDays(-2), BannedUntil = DateTime.UtcNow.AddDays(-1) });
            await arrange.SaveChangesAsync();
        }

        // Act
        using var response = await admin.DeleteAsync("/api/users/" + target.Id);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using (var db = Environment.CreateDbContext())
        {
            var deleted = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
            Assert.NotNull(deleted.DeletedAt);
            Assert.Matches("^deleted-user-[a-z0-9]{8}$", deleted.UserName!);
            Assert.Empty(await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync());
            var credentials = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync();
            Assert.Empty(credentials);
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == other.Id)).RevokedAt);
            var system = await db.GameSystems.AsNoTracking().SingleAsync();
            Assert.Equal("retained", system.Name);
            Assert.Equal("unchanged resource content", system.Description);
            var retainedBan = await db.UserBans.AsNoTracking().SingleAsync();
            Assert.Equal("unchanged moderation text", retainedBan.Reason);
            Assert.Equal(target.Id, retainedBan.UserId);
        }
        using var anonymous = Environment.CreateClient();
        foreach (var credential in new[] { auth, secondAuth })
        {
            using var oldClient = Environment.CreateBearerClient(credential);
            using var bearer = await oldClient.GetAsync("/api/game-systems");
            await HttpAssert.ProblemAsync(bearer, HttpStatusCode.Unauthorized);
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = credential.RefreshToken });
            await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        }
        using var otherBearer = Environment.CreateBearerClient(otherAuth);
        using var otherRead = await otherBearer.GetAsync("/api/game-systems");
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
        using var response = await admin.DeleteAsync("/api/users/" + Guid.NewGuid());

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(count, await db.Users.AsNoTracking().CountAsync());
    }

    [Theory]
    [InlineData("identity")]
    [InlineData("credential")]
    [InlineData("commit")]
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
            bool identity = failure == "identity" && db.ChangeTracker.Entries<AppUser>().Any(x => x.State == EntityState.Modified && x.Entity.Id == target.Id);
            bool credential = failure == "credential" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Deleted);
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
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await AssertUnchangedAsync(target, before);
        await using var db = Environment.CreateDbContext();
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == target.Id)).RevokedAt);
        using var oldClient = Environment.CreateBearerClient(auth);
        using var read = await oldClient.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Fact]
    public async Task Delete_OnLegacyReplacementNameCollision_PreservesOtherAccountAndRetainsId()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(other.Id);
            Assert.NotNull(user);
            Assert.True((await manager.SetUserNameAsync(user, "deleted-user-" + target.Id)).Succeeded);
        });
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");

        // Act
        using var response = await admin.DeleteAsync("/api/users/" + target.Id);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.NotNull((await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id)).DeletedAt);
        var retained = await db.Users.AsNoTracking().SingleAsync(x => x.Id == other.Id);
        Assert.Equal("deleted-user-" + target.Id, retained.UserName);
        Assert.Equal(other.Email, retained.Email);
    }

    private async Task AssertUnchangedAsync(TestActor actor, AppUser before)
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
