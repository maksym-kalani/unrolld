using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class AccountCoordinationTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);

    [Theory]
    [InlineData(AppRoles.User)]
    [InlineData(AppRoles.Moderator)]
    [InlineData("User+Moderator")]
    public async Task DeleteSelf_OnAuthenticatedUser_RetainsIdAndRemovesCredentials(string role)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(role.Split('+'));
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateBearerClient(auth);

        // Act
        using var response = await client.DeleteAsync("/api/users/me");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.NotNull((await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).DeletedAt);
        Assert.Empty(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.False(await db.UserRoles.AsNoTracking().AnyAsync(x => x.UserId == actor.Id));
        using var bearer = await client.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(bearer, HttpStatusCode.Unauthorized);
        using var anonymous = Environment.CreateClient();
        using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        using var login = await anonymous.PostAsJsonAsync("/api/auth/login",
            new LoginRequest { UserName = actor.UserName, Password = actor.Password });
        await HttpAssert.ProblemAsync(login, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Admin+User")]
    [InlineData("Admin+Moderator")]
    [InlineData("Admin+Moderator+User")]
    public async Task DeleteSelf_OnAnyAdminMembership_RejectsWithoutPersistedChanges(string roles)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(roles.Split('+'));
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.True((await manager.AddClaimAsync(user, new Claim("private", actor.Email))).Succeeded);
            Assert.True((await manager.AddLoginAsync(user, new UserLoginInfo("provider", actor.Email, actor.UserName))).Succeeded);
            Assert.True((await manager.SetAuthenticationTokenAsync(user, "provider", "key", actor.Email)).Succeeded);
            Assert.True((await manager.ResetAuthenticatorKeyAsync(user)).Succeeded);
        });
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = actor.Id,
                BannedByUserId = actor.Id,
                UnbannedByUserId = actor.Id,
                BannedAt = DateTime.UtcNow.AddDays(-2),
                BannedUntil = DateTime.UtcNow.AddDays(-1),
                UnbannedAt = DateTime.UtcNow.AddDays(-1),
                Reason = "retained history",
                UnbanReason = "retained lift"
            });
            await arrange.SaveChangesAsync();
        }
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateBearerClient(auth);
        string before = await ReadDeletionStateAsync();

        // Act
        using var response = await client.DeleteAsync("/api/users/me");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.True(before == await ReadDeletionStateAsync());
        using var read = await client.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var anonymous = Environment.CreateClient();
        using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
    }

    private async Task<string> ReadDeletionStateAsync()
    {
        await using var db = Environment.CreateDbContext();
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            Users = await db.Users.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
            Roles = await db.UserRoles.AsNoTracking().OrderBy(x => x.UserId).ThenBy(x => x.RoleId).ToListAsync(),
            Claims = await db.UserClaims.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
            Logins = await db.UserLogins.AsNoTracking().OrderBy(x => x.UserId).ThenBy(x => x.LoginProvider).ToListAsync(),
            Tokens = await db.UserTokens.AsNoTracking().OrderBy(x => x.UserId).ThenBy(x => x.LoginProvider).ThenBy(x => x.Name).ToListAsync(),
            Refresh = await db.RefreshTokens.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
            History = await db.UserBans.AsNoTracking().OrderBy(x => x.Id).ToListAsync()
        });
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Admin+User")]
    [InlineData("self")]
    public async Task Delete_OnAdministrativeAdminTarget_RejectsAllMembershipCombinations(string roles)
    {
        // Arrange
        string memberships = roles == "self" ? AppRoles.Admin : roles;
        var target = await Environment.CreateActorAsync(memberships.Split('+'));
        using var client = roles == "self"
            ? Environment.CreateBearerClient(await Environment.LoginAsync(target))
            : await Environment.CreateAuthenticatedClientAsync(AppRoles.Admin);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);

        // Act
        using var response = await client.DeleteAsync("/api/users/" + target.Id);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(memberships.Split('+').Length, await db.UserRoles.CountAsync(x => x.UserId == target.Id));
    }

    [Theory]
    [InlineData("ban")]
    [InlineData("lockout")]
    public async Task DeleteSelf_OnRestrictedAdmin_RejectsAuthenticationWithoutChanges(string restriction)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.Admin);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await using (var arrange = Environment.CreateDbContext())
        {
            var seeded = await arrange.Users.SingleAsync(x => x.Id != actor.Id);
            seeded.PasswordHash = null;
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            if (restriction == "lockout") user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
            else arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = actor.Id,
                BannedAt = DateTime.UtcNow,
                Reason = "restricted actor"
            });
            await arrange.SaveChangesAsync();
        }

        // Act
        using var response = await client.DeleteAsync("/api/users/me");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.True(await db.Users.AsNoTracking().AnyAsync(x => x.Id == actor.Id));
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
    }

    [Fact]
    public async Task DeleteSelf_OnIdentityConcurrency_ReturnsSafeConflictAfterOneAttemptWithoutPartialCleanup()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        int attempts = 0;
        _save.BeforeSave = db =>
        {
            if (db.ChangeTracker.Entries<AppUser>().Any(x => x.State == EntityState.Modified && x.Entity.Id == actor.Id))
            {
                Interlocked.Increment(ref attempts);
                throw new DbUpdateConcurrencyException("injected-identity-delete-detail");
            }
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.DeleteAsync("/api/users/me");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(1, attempts);
        Assert.DoesNotContain("injected-identity-delete-detail", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Single(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id && x.RevokedAt == null).ToListAsync());
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
    }

    [Fact]
    public async Task DeleteSelf_OnFullIdentityInventory_RemovesPiiAndRetainsParticipantIds()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.Moderator);
        var other = await Environment.CreateActorAsync(AppRoles.User);
        using var staff = await Environment.CreateAuthenticatedClientAsync(AppRoles.Admin);
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.True((await manager.AddClaimAsync(user, new Claim("private", actor.Email))).Succeeded);
            Assert.True((await manager.AddLoginAsync(user, new UserLoginInfo("provider", actor.Email, actor.UserName))).Succeeded);
            Assert.True((await manager.SetAuthenticationTokenAsync(user, "provider", "key", actor.Email)).Succeeded);
            Assert.True((await manager.ResetAuthenticatorKeyAsync(user)).Succeeded);
        });
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.PhoneNumber = "+123456789";
            user.PhoneNumberConfirmed = true;
            user.EmailConfirmed = true;
            user.AccessFailedCount = 2;
            foreach (var reason in new RevokeReason?[] { null, RevokeReason.Rotated, RevokeReason.UserRevoked, RevokeReason.SecurityRevocation })
            {
                arrange.RefreshTokens.Add(new RefreshToken
                {
                    Id = Guid.NewGuid(),
                    UserId = actor.Id,
                    Token = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
                    CreatedAt = DateTime.UtcNow.AddDays(-2),
                    ExpiresAt = reason is null ? DateTime.UtcNow.AddDays(-1) : DateTime.UtcNow.AddDays(1),
                    RevokedAt = reason is null ? null : DateTime.UtcNow.AddDays(-1),
                    RevokeReason = reason
                });
            }
            arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = actor.Id,
                BannedByUserId = actor.Id,
                UnbannedByUserId = actor.Id,
                BannedAt = DateTime.UtcNow.AddDays(-2),
                BannedUntil = DateTime.UtcNow.AddDays(-1),
                UnbannedAt = DateTime.UtcNow.AddDays(-1),
                Reason = "retained content",
                UnbanReason = "retained lift"
            });
            arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = other.Id,
                BannedByUserId = actor.Id,
                BannedAt = DateTime.UtcNow.AddDays(-2),
                BannedUntil = DateTime.UtcNow.AddDays(-1),
                Reason = "other retained content"
            });
            await arrange.SaveChangesAsync();
        }

        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.NotEmpty((await manager.GenerateNewTwoFactorRecoveryCodesAsync(user, 3))!);
        });
        await using (var arrange = Environment.CreateDbContext())
        {
            (await arrange.Users.SingleAsync(x => x.Id == actor.Id)).TwoFactorEnabled = true;
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var bansBefore = await baseline.UserBans.AsNoTracking().OrderBy(x => x.Id).ToListAsync();

        // Act
        using var response = await client.DeleteAsync("/api/users/me");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var deleted = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.NotNull(deleted.DeletedAt);
        Assert.False(before.SecurityStamp == deleted.SecurityStamp);
        Assert.False(before.ConcurrencyStamp == deleted.ConcurrencyStamp);
        Assert.Matches("^deleted-user-[a-z0-9]{8}$", deleted.UserName!);
        Assert.Equal(deleted.UserName!.ToUpperInvariant(), deleted.NormalizedUserName);
        Assert.Null(deleted.Email);
        Assert.Null(deleted.NormalizedEmail);
        Assert.False(deleted.EmailConfirmed);
        Assert.Null(deleted.PhoneNumber);
        Assert.False(deleted.PhoneNumberConfirmed);
        Assert.Null(deleted.PasswordHash);
        Assert.False(deleted.TwoFactorEnabled);
        Assert.False(deleted.LockoutEnabled);
        Assert.Null(deleted.LockoutEnd);
        Assert.Equal(0, deleted.AccessFailedCount);
        Assert.Equal(DateTime.UnixEpoch, deleted.CreatedAt);
        Assert.False(await db.UserClaims.AnyAsync(x => x.UserId == actor.Id));
        Assert.False(await db.UserLogins.AnyAsync(x => x.UserId == actor.Id));
        Assert.False(await db.UserTokens.AnyAsync(x => x.UserId == actor.Id));
        Assert.False(await db.UserRoles.AnyAsync(x => x.UserId == actor.Id));
        Assert.False(await db.RefreshTokens.AnyAsync(x => x.UserId == actor.Id));
        var rows = await db.UserBans.AsNoTracking().ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.True(System.Text.Json.JsonSerializer.Serialize(bansBefore)
            == System.Text.Json.JsonSerializer.Serialize(rows.OrderBy(x => x.Id)));
        Assert.All(rows, row => Assert.Equal(actor.Id, row.BannedByUserId));
        Assert.Equal(actor.Id, rows.Single(x => x.UserId == actor.Id).UnbannedByUserId);
        Assert.Null(rows.Single(x => x.UserId == other.Id).UnbannedByUserId);
        Assert.Equal("retained lift", rows.Single(x => x.UserId == actor.Id).UnbanReason);
        var history = await staff.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans");
        Assert.NotNull(history);
        Assert.All(history.Items, row =>
        {
            Assert.Equal(actor.Id, row.BannedByUserId);
            Assert.Equal(deleted.UserName, row.BannedByUserName);
            Assert.Equal(string.Empty, row.BannedByEmail);
        });
        var deletedTarget = Assert.Single(history.Items, x => x.UserId == actor.Id);
        Assert.Equal(deleted.UserName, deletedTarget.UserName);
        Assert.Equal(deleted.UserName, deletedTarget.UnbannedByUserName);
        Assert.Equal(actor.Id, deletedTarget.UnbannedByUserId);
        Assert.Equal(string.Empty, deletedTarget.UserEmail);
        Assert.Equal(string.Empty, deletedTarget.UnbannedByEmail);
        var former = await staff.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans?TargetUserId=" + actor.Id);
        Assert.NotNull(former);
        Assert.Equal(actor.Id, Assert.Single(former.Items).UserId);
        Assert.Equal(1, former.TotalCount);
        var issuer = await staff.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans?IssuerUserId=" + actor.Id);
        Assert.NotNull(issuer);
        Assert.Equal(2, issuer.TotalCount);
        Assert.Equal(2, issuer.Items.Count);
    }

    [Theory]
    [InlineData("password")]
    [InlineData("locked")]
    [InlineData("banned")]
    [InlineData("two-factor")]
    public async Task DeleteSelf_OnUnusableOtherAdmin_RejectsAdminDeletionWithoutChanges(string restriction)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.Admin);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await using (var arrange = Environment.CreateDbContext())
        {
            var other = await arrange.Users.SingleAsync(x => x.Id != actor.Id);
            if (restriction == "password") other.PasswordHash = null;
            if (restriction == "locked") other.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
            if (restriction == "two-factor")
            {
                other.TwoFactorEnabled = true;
                other.EmailConfirmed = true;
            }
            if (restriction == "banned") arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = other.Id,
                BannedAt = DateTime.UtcNow,
                Reason = "blocked"
            });
            await arrange.SaveChangesAsync();
        }

        // Act
        using var response = await client.DeleteAsync("/api/users/me");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        await using var db = Environment.CreateDbContext();
        Assert.True(await db.Users.AsNoTracking().AnyAsync(x => x.Id == actor.Id));
        Assert.Single(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id && x.RevokedAt == null).ToListAsync());
    }

    [Fact]
    public async Task DeleteSelf_OnOtherAdminWithUsablePasswordPath_StillRejectsAdminDeletion()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.Admin);
        var other = await Environment.CreateActorAsync(AppRoles.Admin);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(other.Id);
            Assert.NotNull(user);
            Assert.True((await manager.SetTwoFactorEnabledAsync(user, true)).Succeeded);
            Assert.Empty(await manager.GetValidTwoFactorProvidersAsync(user));
        });
        await using (var arrange = Environment.CreateDbContext())
        {
            var seeded = await arrange.Users.SingleAsync(x => x.Id != actor.Id && x.Id != other.Id);
            seeded.PasswordHash = null;
            await arrange.SaveChangesAsync();
        }
        using var working = Environment.CreateBearerClient(await Environment.LoginAsync(other));

        // Act
        using var response = await client.DeleteAsync("/api/users/me");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        await using var db = Environment.CreateDbContext();
        Assert.True(await db.Users.AsNoTracking().AnyAsync(x => x.Id == actor.Id));
        Assert.True(await db.Users.AsNoTracking().AnyAsync(x => x.Id == other.Id));
        using var read = await working.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteSelf_OnOverlappingOtherAdminFifthFailure_RejectsWithoutUndoingLockout(bool lockoutFirst)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.Admin);
        var other = await Environment.CreateActorAsync(AppRoles.Admin);
        var auth = await Environment.LoginAsync(actor);
        var otherAuth = await Environment.LoginAsync(other);
        using var client = Environment.CreateBearerClient(auth);
        using var anonymous = Environment.CreateClient();
        var wrongPassword = new LoginRequest { UserName = other.UserName, Password = "Wrong-password1!" };
        for (int index = 0; index < 4; index++)
        {
            using var failure = await anonymous.PostAsJsonAsync("/api/auth/login", wrongPassword);
            await HttpAssert.ProblemAsync(failure, HttpStatusCode.Unauthorized);
        }
        await using (var arrange = Environment.CreateDbContext())
        {
            var seeded = await arrange.Users.SingleAsync(x => x.Id != actor.Id && x.Id != other.Id);
            seeded.PasswordHash = null;
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var actorBefore = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var otherBefore = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == other.Id);
        Assert.Equal(4, otherBefore.AccessFailedCount);
        Assert.Null(otherBefore.LockoutEnd);
        var lockoutGate = new AsyncGate();
        int lockoutSaves = 0;
        _save.BeforeSave = db =>
        {
            bool locking = db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == other.Id
                && x.State == EntityState.Modified && x.Entity.LockoutEnd > DateTimeOffset.UtcNow);
            return locking && Interlocked.Increment(ref lockoutSaves) == 1
                ? lockoutGate.EnterAsync() : Task.CompletedTask;
        };
        var started = DateTimeOffset.UtcNow;

        // Act & Assert
        var locking = anonymous.PostAsJsonAsync("/api/auth/login", wrongPassword);
        try
        {
            await lockoutGate.Arrived;
            Assert.False(locking.IsCompleted);
            if (lockoutFirst)
            {
                lockoutGate.Release();
                await HttpAssert.ProblemAsync(await locking, HttpStatusCode.Unauthorized);
            }
            using var deleted = await client.DeleteAsync("/api/users/me");
            await HttpAssert.ProblemAsync(deleted, HttpStatusCode.Forbidden);
            lockoutGate.Release();
            using var locked = await locking;
            await HttpAssert.ProblemAsync(locked, HttpStatusCode.Unauthorized);
        }
        finally
        {
            lockoutGate.Release();
            _save.BeforeSave = null;
        }

        // Assert
        Assert.Equal(1, lockoutSaves);
        await using var db = Environment.CreateDbContext();
        var otherAfter = await db.Users.AsNoTracking().SingleAsync(x => x.Id == other.Id);
        Assert.Equal(0, otherAfter.AccessFailedCount);
        Assert.NotNull(otherAfter.LockoutEnd);
        Assert.InRange(otherAfter.LockoutEnd.Value, started.AddMinutes(15), DateTimeOffset.UtcNow.AddMinutes(15));
        Assert.True(otherBefore.PasswordHash == otherAfter.PasswordHash);
        Assert.True(otherBefore.SecurityStamp == otherAfter.SecurityStamp);
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == other.Id).ToListAsync());
        Assert.Single(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == other.Id && x.RevokedAt == null).ToListAsync());
        Assert.Empty(await db.UserBans.AsNoTracking().ToListAsync());
        var actorAfter = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(actorBefore.PasswordHash == actorAfter.PasswordHash);
        Assert.True(actorBefore.SecurityStamp == actorAfter.SecurityStamp);
        Assert.Null(actorAfter.DeletedAt);
        Assert.Null(actorAfter.LockoutEnd);
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Single(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id && x.RevokedAt == null).ToListAsync());
        using var read = await client.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var retry = await anonymous.PostAsJsonAsync("/api/auth/login",
            new LoginRequest { UserName = other.UserName, Password = other.Password });
        await HttpAssert.ProblemAsync(retry, HttpStatusCode.Unauthorized);
        using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = otherAuth.RefreshToken });
        await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        await using var settled = Environment.CreateDbContext();
        var stillLocked = await settled.Users.AsNoTracking().SingleAsync(x => x.Id == other.Id);
        Assert.Equal(otherAfter.LockoutEnd, stillLocked.LockoutEnd);
        Assert.Equal(otherAfter.AccessFailedCount, stillLocked.AccessFailedCount);
        Assert.True(otherAfter.SecurityStamp == stillLocked.SecurityStamp);
        Assert.True(otherAfter.PasswordHash == stillLocked.PasswordHash);
    }

    [Fact]
    public async Task DeleteSelf_OnOverlappingRemainingAdmins_RejectsBothWithoutChanges()
    {
        // Arrange
        var leftActor = await Environment.CreateActorAsync(AppRoles.Admin);
        var rightActor = await Environment.CreateActorAsync(AppRoles.Admin);
        using var leftClient = Environment.CreateBearerClient(await Environment.LoginAsync(leftActor));
        using var rightClient = Environment.CreateBearerClient(await Environment.LoginAsync(rightActor));
        await using (var arrange = Environment.CreateDbContext())
        {
            var seeded = await arrange.Users.SingleAsync(x => x.Id != leftActor.Id && x.Id != rightActor.Id);
            seeded.PasswordHash = null;
            await arrange.SaveChangesAsync();
        }
        var target = await Environment.CreateActorAsync(AppRoles.User);
        string before = await ReadDeletionStateAsync();
        int saves = 0;
        _save.BeforeSave = _ =>
        {
            Interlocked.Increment(ref saves);
            return Task.CompletedTask;
        };

        // Act
        var left = leftClient.DeleteAsync("/api/users/me");
        var right = rightClient.DeleteAsync("/api/users/me");
        using var first = await left;
        using var second = await right;
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(first, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(second, HttpStatusCode.Forbidden);
        Assert.Equal(0, saves);
        Assert.True(before == await ReadDeletionStateAsync());
        using var bearer = Environment.CreateBearerClient(await Environment.LoginAsync(leftActor));
        using var read = await bearer.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var grant = await bearer.PostAsJsonAsync("/api/admin/assign-role", new AssignRoleRequest
        {
            UserName = target.UserName,
            Role = AppRoles.Moderator
        });
        Assert.Equal(HttpStatusCode.NoContent, grant.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(AppRoles.Admin, await db.UserRoles.Where(x => x.UserId == leftActor.Id)
            .Select(x => x.Role.Name).SingleAsync());
        Assert.Equal(2, await db.Users.CountAsync(x => x.PasswordHash != null
            && x.UserRoles.Any(link => link.Role.Name == AppRoles.Admin)));
    }
}
