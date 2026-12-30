using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Unrolld.IntegrationTests.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Moderation;

public sealed class ModerationTests : IntegrationTestBase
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
    [InlineData("Admin", "Admin", HttpStatusCode.Forbidden)]
    [InlineData("Admin", "Moderator", HttpStatusCode.NoContent)]
    [InlineData("Admin", "User", HttpStatusCode.NoContent)]
    [InlineData("Moderator", "Admin", HttpStatusCode.Forbidden)]
    [InlineData("Moderator", "Moderator", HttpStatusCode.Forbidden)]
    [InlineData("Moderator", "User", HttpStatusCode.NoContent)]
    [InlineData("Moderator", "", HttpStatusCode.NoContent)]
    [InlineData("Moderator", "Visitor", HttpStatusCode.NoContent)]
    [InlineData("Admin", "Admin+User", HttpStatusCode.Forbidden)]
    [InlineData("Moderator", "Moderator+User", HttpStatusCode.Forbidden)]
    [InlineData("Admin", "Moderator+User", HttpStatusCode.NoContent)]
    [InlineData("Admin+User", "Moderator", HttpStatusCode.NoContent)]
    [InlineData("Moderator+User", "User", HttpStatusCode.NoContent)]
    [InlineData("Moderator+User", "Admin+User", HttpStatusCode.Forbidden)]
    public async Task BanAndLift_OnRankPairs_EnforcesStrictHierarchyButPermitsHistory(string actorRole, string targetRole, HttpStatusCode expected)
    {
        // Arrange
        var target = await Environment.CreateActorAsync(targetRole.Split('+', StringSplitOptions.RemoveEmptyEntries));
        var actingAccount = await Environment.CreateActorAsync(actorRole.Split('+', StringSplitOptions.RemoveEmptyEntries));
        using var actor = Environment.CreateBearerClient(await Environment.LoginAsync(actingAccount));
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);

        // Act
        using var ban = await actor.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "reason" });
        using var lift = await actor.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = target.Id, UnbanReason = "lift" });
        using var history = await actor.GetAsync("/api/bans?UserId=" + target.Id);

        // Assert
        Assert.Equal(expected, ban.StatusCode);
        Assert.Equal(expected, lift.StatusCode);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        var bans = await db.UserBans.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync();
        if (expected == HttpStatusCode.Forbidden)
        {
            await HttpAssert.ProblemAsync(ban, expected);
            await HttpAssert.ProblemAsync(lift, expected);
            Assert.Empty(bans);
            Assert.Equal(before.LockoutEnd, after.LockoutEnd);
            Assert.True(before.SecurityStamp == after.SecurityStamp);
        }
        else
        {
            Assert.NotNull(Assert.Single(bans).UnbannedAt);
        }
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("User", HttpStatusCode.Forbidden)]
    [InlineData("", HttpStatusCode.Forbidden)]
    [InlineData("Visitor", HttpStatusCode.Forbidden)]
    public async Task Endpoints_OnInsufficientRole_DenyBeforeValidationOrDisclosure(string? role, HttpStatusCode expected)
    {
        // Arrange
        using var client = await Environment.CreateRoleClientAsync(role);

        // Act
        using var ban = await client.PostAsJsonAsync("/api/bans", new BanUserRequest());
        using var lift = await client.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest());
        using var history = await client.GetAsync("/api/bans?SortDirection=invalid");

        // Assert
        await HttpAssert.ProblemAsync(ban, expected);
        await HttpAssert.ProblemAsync(lift, expected);
        await HttpAssert.ProblemAsync(history, expected);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.UserBans.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Moderator")]
    public async Task BanAndLift_OnSelfOrMissingTarget_ReturnsDefinedProblemsWithoutWrites(string role)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(role);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));

        // Act
        using var selfBan = await client.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = actor.Id, Reason = "self" });
        using var selfLift = await client.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = actor.Id });
        using var missingBan = await client.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = long.MaxValue, Reason = "missing" });
        using var missingLift = await client.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = long.MaxValue });

        // Assert
        await HttpAssert.ProblemAsync(selfBan, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(selfLift, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(missingBan, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(missingLift, HttpStatusCode.NotFound);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.UserBans.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("temporary-ban")]
    [InlineData("permanent-ban")]
    [InlineData("replacement")]
    [InlineData("lift")]
    public async Task BanOrLift_OnIndependentPasswordLockout_PreservesDeadlineAndOnlyLiftResetsCounter(string operation)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var actor = await Environment.CreateActorAsync("Moderator");
        using var staff = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        if (operation is "replacement" or "lift")
        {
            using var initial = await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "original" });
            Assert.Equal(HttpStatusCode.NoContent, initial.StatusCode);
        }
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            user.AccessFailedCount = 3;
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        bool lift = operation == "lift";
        DateTime? until = operation == "permanent-ban" ? null : DateTime.UtcNow.AddMinutes(5);

        // Act
        using var response = lift
            ? await staff.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = target.Id, UnbanReason = "reviewed" })
            : await staff.PostAsJsonAsync("/api/bans", new BanUserRequest
            {
                UserId = target.Id,
                Reason = "new restriction",
                BannedUntil = until
            });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(before.LockoutEnabled, after.LockoutEnabled);
        Assert.Equal(lift ? 0 : before.AccessFailedCount, after.AccessFailedCount);
        Assert.Equal(before.DeletedAt, after.DeletedAt);
        Assert.Equal(before.PasswordHash, after.PasswordHash);
        var rows = await db.UserBans.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync();
        Assert.Equal(operation == "replacement" ? 2 : 1, rows.Count);
        Assert.Equal(lift ? 0 : 1, rows.Count(x => x.UnbannedAt is null && (x.BannedUntil is null || x.BannedUntil > DateTime.UtcNow)));
        if (operation == "replacement")
        {
            var predecessor = Assert.Single(rows, x => x.UnbannedAt is not null);
            Assert.Equal(actor.Id, predecessor.UnbannedByUserId);
            Assert.Equal("Superseded by new ban.", predecessor.UnbanReason);
            Assert.Equal(predecessor.UnbannedAt, Assert.Single(rows, x => x.UnbannedAt is null).BannedAt);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task BanOrLift_OnDeletedTargetOrMultipleActiveBans_RefusesWithoutStoredChanges(bool deleted, bool lift)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        await Environment.LoginAsync(target);
        var actor = await Environment.CreateActorAsync("Moderator");
        using var staff = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.DeletedAt = deleted ? DateTime.UtcNow : null;
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            user.AccessFailedCount = 3;
            arrange.UserBans.Add(new UserBan { UserId = target.Id, BannedByUserId = actor.Id, BannedAt = DateTime.UtcNow.AddDays(-2), Reason = "older" });
            if (!deleted)
                arrange.UserBans.Add(new UserBan { UserId = target.Id, BannedByUserId = actor.Id, BannedAt = DateTime.UtcNow.AddDays(-1), BannedUntil = DateTime.UtcNow.AddDays(1), Reason = "newer" });
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        var historyBefore = await baseline.UserBans.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        var tokenBefore = await baseline.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == target.Id);
        var rolesBefore = await baseline.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id).Select(x => x.RoleId).ToListAsync();

        // Act
        using var response = lift
            ? await staff.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = target.Id, UnbanReason = "must not write" })
            : await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "must not write", BannedUntil = DateTime.UtcNow.AddMinutes(5) });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal((before.LockoutEnd, before.LockoutEnabled, before.AccessFailedCount, before.DeletedAt, before.SecurityStamp, before.ConcurrencyStamp, before.PasswordHash),
            (after.LockoutEnd, after.LockoutEnabled, after.AccessFailedCount, after.DeletedAt, after.SecurityStamp, after.ConcurrencyStamp, after.PasswordHash));
        var historyAfter = await db.UserBans.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(historyBefore.Select(x => (x.Id, x.UserId, x.BannedAt, x.BannedUntil, x.BannedByUserId, x.Reason, x.UnbannedAt, x.UnbannedByUserId, x.UnbanReason)),
            historyAfter.Select(x => (x.Id, x.UserId, x.BannedAt, x.BannedUntil, x.BannedByUserId, x.Reason, x.UnbannedAt, x.UnbannedByUserId, x.UnbanReason)));
        var tokenAfter = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == target.Id);
        Assert.Equal((tokenBefore.Id, tokenBefore.Token, tokenBefore.CreatedAt, tokenBefore.ExpiresAt, tokenBefore.RevokedAt, tokenBefore.RevokeReason),
            (tokenAfter.Id, tokenAfter.Token, tokenAfter.CreatedAt, tokenAfter.ExpiresAt, tokenAfter.RevokedAt, tokenAfter.RevokeReason));
        Assert.Equal(rolesBefore, await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id).Select(x => x.RoleId).ToListAsync());
    }

    [Theory]
    [InlineData("+02:00", 2)]
    [InlineData("", 0)]
    public async Task Ban_OnExpiryWithOrWithoutOffset_PersistsExpectedUtcInstant(string offset, int offsetHours)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var staff = await Environment.CreateRoleClientAsync("Moderator");
        var expectedEnd = DateTime.UtcNow.Date.AddDays(2);
        var input = expectedEnd.AddHours(offsetHours).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + offset;

        // Act
        using var ban = await staff.PostAsJsonAsync("/api/bans", new { UserId = target.Id, Reason = "reason", BannedUntil = input });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        await using var db = Environment.CreateDbContext();
        var row = await db.UserBans.AsNoTracking().SingleAsync(x => x.UserId == target.Id);
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(expectedEnd, row.BannedUntil);
        Assert.Equal(DateTimeKind.Utc, row.BannedUntil?.Kind);
        Assert.Null(user.LockoutEnd);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ban_OnPermanentOrTemporaryRestriction_PersistsAndCutsOffCredentialsUntilLift(bool temporary)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var actor = await Environment.CreateActorAsync("Moderator");
        var oldAuth = await Environment.LoginAsync(target);
        var secondAuth = await Environment.LoginAsync(target);
        var other = await Environment.CreateActorAsync("User");
        var otherAuth = await Environment.LoginAsync(other);
        using var staff = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var oldBearer = Environment.CreateBearerClient(oldAuth);
        using var anonymous = Environment.CreateClient();
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        DateTime? until = temporary ? DateTime.UtcNow.AddDays(2) : null;
        string reason = new('r', 500);

        // Act
        using var ban = await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = reason, BannedUntil = until });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        Assert.True(ban.Headers.CacheControl?.NoStore);
        await using (var db = Environment.CreateDbContext())
        {
            var row = await db.UserBans.AsNoTracking().SingleAsync();
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
            Assert.Equal(target.Id, row.UserId);
            Assert.Equal(actor.Id, row.BannedByUserId);
            Assert.Equal(reason, row.Reason);
            Assert.Equal(temporary, row.BannedUntil is not null);
            if (temporary)
                Assert.InRange((row.BannedUntil!.Value - until!.Value).Duration(), TimeSpan.Zero, TimeSpan.FromMilliseconds(1));
            Assert.Null(row.UnbannedAt);
            Assert.Equal(before.LockoutEnabled, user.LockoutEnabled);
            Assert.Equal(before.LockoutEnd, user.LockoutEnd);
            Assert.False(before.SecurityStamp == user.SecurityStamp);
            Assert.True(before.PasswordHash == user.PasswordHash);
            var credentials = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync();
            Assert.Equal(2, credentials.Count);
            Assert.True(credentials.Select(x => x.Token).ToHashSet().SetEquals(
                new[] { AccountAccessTests.Hash(oldAuth.RefreshToken), AccountAccessTests.Hash(secondAuth.RefreshToken) }));
            Assert.All(credentials, token =>
            {
                Assert.NotNull(token.RevokedAt);
                Assert.Equal(RevokeReason.SecurityRevocation, token.RevokeReason);
            });
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == other.Id)).RevokedAt);
        }
        foreach (var credential in new[] { oldAuth, secondAuth })
        {
            using var bearer = Environment.CreateBearerClient(credential);
            using var stale = await bearer.GetAsync("/api/games");
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = credential.RefreshToken });
            await HttpAssert.ProblemAsync(stale, HttpStatusCode.Unauthorized);
            await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        }
        using var otherBearer = Environment.CreateBearerClient(otherAuth);
        using var otherRead = await otherBearer.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, otherRead.StatusCode);
        using var wrong = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = target.UserName, Password = AccountAccessTests.Password("minimum") });
        using var correct = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = target.UserName, Password = target.Password });
        await HttpAssert.ProblemAsync(wrong, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(correct, HttpStatusCode.Unauthorized);
        Assert.DoesNotContain(reason, await wrong.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains(reason, await correct.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains(temporary ? "until" : "permanent", await correct.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.AccessFailedCount = 3;
            await arrange.SaveChangesAsync();
        }
        using var lift = await staff.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = target.Id, UnbanReason = "  retained lift text  " });
        Assert.Equal(HttpStatusCode.NoContent, lift.StatusCode);
        Assert.True(lift.Headers.CacheControl?.NoStore);
        await using (var db = Environment.CreateDbContext())
        {
            var row = await db.UserBans.AsNoTracking().SingleAsync();
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
            Assert.NotNull(row.UnbannedAt);
            Assert.Equal(actor.Id, row.UnbannedByUserId);
            Assert.Equal("  retained lift text  ", row.UnbanReason);
            Assert.Null(user.LockoutEnd);
            Assert.Equal(0, user.AccessFailedCount);
            Assert.True(before.PasswordHash == user.PasswordHash);
            Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync());
        }
        using var stillStale = await oldBearer.GetAsync("/api/games");
        await HttpAssert.ProblemAsync(stillStale, HttpStatusCode.Unauthorized);
        var newAuth = await Environment.LoginAsync(target);
        using var fresh = Environment.CreateBearerClient(newAuth);
        using var read = await fresh.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, target);
        using var reset = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = target.Email,
            Token = proof,
            NewPassword = AccountAccessTests.Password("minimum")
        });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
    }

    [Fact]
    public async Task Ban_OnExistingBan_ClosesPredecessorAndRetainsReplacementAttribution()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var actor = await Environment.CreateActorAsync("Admin");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var first = await client.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "original" });
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        await using var baseline = Environment.CreateDbContext();
        var old = await baseline.UserBans.AsNoTracking().SingleAsync();

        // Act
        using var response = await client.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "replacement", BannedUntil = DateTime.UtcNow.AddDays(1) });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var rows = await db.UserBans.AsNoTracking().ToListAsync();
        Assert.Equal(2, rows.Count);
        var predecessor = rows.Single(x => x.Id == old.Id);
        Assert.Equal(old.BannedAt, predecessor.BannedAt);
        Assert.Equal(old.Reason, predecessor.Reason);
        Assert.NotNull(predecessor.UnbannedAt);
        Assert.Equal(actor.Id, predecessor.UnbannedByUserId);
        Assert.Equal("Superseded by new ban.", predecessor.UnbanReason);
        var current = Assert.Single(rows, x => x.UnbannedAt is null);
        Assert.Equal("replacement", current.Reason);
        Assert.Equal(predecessor.UnbannedAt, current.BannedAt);
    }

    [Fact]
    public async Task Ban_OnExpiredHistory_AddsOneActiveBanWithoutChangingLockoutOrExpiredRows()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            user.AccessFailedCount = 3;
            arrange.UserBans.AddRange(
                new UserBan { UserId = target.Id, BannedAt = DateTime.UtcNow.AddDays(-4), BannedUntil = DateTime.UtcNow.AddDays(-3), Reason = "older expired" },
                new UserBan { UserId = target.Id, BannedAt = DateTime.UtcNow.AddDays(-2), BannedUntil = DateTime.UtcNow.AddDays(-1), Reason = "newer expired" });
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        var historyBefore = await baseline.UserBans.AsNoTracking().OrderBy(x => x.Id).ToListAsync();

        // Act
        using var response = await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "new restriction" });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        var rows = await db.UserBans.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(3, rows.Count);
        Assert.Equal("new restriction", Assert.Single(rows, x => x.BannedUntil is null).Reason);
        Assert.Equal(historyBefore.Select(x => (x.Id, x.Reason, x.BannedAt, x.BannedUntil)),
            rows.Where(x => x.BannedUntil is not null).Select(x => (x.Id, x.Reason, x.BannedAt, x.BannedUntil)));
        Assert.All(rows, row =>
        {
            Assert.Null(row.UnbannedAt);
            Assert.Null(row.UnbannedByUserId);
            Assert.Null(row.UnbanReason);
        });
    }

    [Theory]
    [InlineData("blank-reason")]
    [InlineData("missing-target")]
    [InlineData("long-reason")]
    [InlineData("nul-reason")]
    [InlineData("nul-target")]
    [InlineData("past-end")]
    [InlineData("long-lift")]
    [InlineData("nul-lift")]
    [InlineData("nul-target-lift")]
    [InlineData("blank-target-lift")]
    public async Task BanOrLift_OnInvalidFields_RejectsWithoutStoredChanges(string category)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        bool lifting = category.EndsWith("lift", StringComparison.Ordinal);
        var request = new BanUserRequest { UserId = target.Id, Reason = "valid" };
        switch (category)
        {
            case "blank-reason": request.Reason = "  "; break;
            case "missing-target": request.UserId = 0L; break;
            case "long-reason": request.Reason = new string('x', 501); break;
            case "nul-reason": request.Reason = "bad\0text"; break;
            case "nul-target": request.UserId = -1L; break;
            case "past-end": request.BannedUntil = DateTime.UtcNow.AddMinutes(-1); break;
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);

        // Act
        string liftReason = category switch { "long-lift" => new string('x', 501), "nul-lift" => "bad\0text", _ => "valid" };
        using var response = lifting
            ? await client.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest
            {
                UserId = category switch { "nul-target-lift" => -1L, "blank-target-lift" => 0L, _ => target.Id },
                UnbanReason = liftReason
            })
            : await client.PostAsJsonAsync("/api/bans", request);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Empty(await db.UserBans.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("save", false)]
    [InlineData("commit", false)]
    [InlineData("save", true)]
    [InlineData("commit", true)]
    public async Task Ban_OnMultiwriteFailure_RollsBackHistoryIdentityAndCredentials(string failure, bool replacement)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        await Environment.LoginAsync(target);
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            user.AccessFailedCount = 3;
            if (replacement)
                arrange.UserBans.Add(new UserBan { UserId = target.Id, BannedAt = DateTime.UtcNow.AddDays(-1), Reason = "original" });
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        var historyBefore = await baseline.UserBans.AsNoTracking().ToListAsync();
        _save.BeforeSave = db => failure == "save" && db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Modified)
            ? throw new InvalidOperationException("injected-ban-credential-failure") : Task.CompletedTask;
        _commit.Fail = failure == "commit";

        // Act
        using var response = await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "must rollback" });
        _save.BeforeSave = null;
        _commit.Fail = false;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        var historyAfter = await db.UserBans.AsNoTracking().ToListAsync();
        Assert.Equal(historyBefore.Select(x => (x.Id, x.Reason, x.BannedAt, x.UnbannedAt, x.UnbannedByUserId, x.UnbanReason)),
            historyAfter.Select(x => (x.Id, x.Reason, x.BannedAt, x.UnbannedAt, x.UnbannedByUserId, x.UnbanReason)));
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == target.Id)).RevokedAt);
    }

    [Fact]
    public async Task Unban_OnCommitFailure_RollsBackLiftAndIdentityCounterWrites()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var ban = await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "must remain" });
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.AccessFailedCount = 3;
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        _commit.Fail = true;

        // Act
        using var response = await staff.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = target.Id, UnbanReason = "must rollback" });
        _commit.Fail = false;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        var row = await db.UserBans.AsNoTracking().SingleAsync();
        Assert.Null(row.UnbannedAt);
        Assert.Null(row.UnbannedByUserId);
        Assert.Null(row.UnbanReason);
    }

    [Fact]
    public async Task Ban_OnNaturalExpiry_AllowsNewLoginWithoutRevivingOldCredentialsOrWritingLift()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var old = await Environment.LoginAsync(target);
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var ban = await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = target.Id, Reason = "expires", BannedUntil = DateTime.UtcNow.AddDays(1) });
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        using var client = Environment.CreateClient();
        using var beforeExpiry = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = target.UserName, Password = target.Password });
        await HttpAssert.ProblemAsync(beforeExpiry, HttpStatusCode.Unauthorized);
        Assert.Contains("expires", await beforeExpiry.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        DateTime end;
        await using (var arrange = Environment.CreateDbContext())
        {
            var arrangedBan = await arrange.UserBans.SingleAsync(x => x.UserId == target.Id);
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            Assert.Null(arrangedBan.UnbannedAt);
            Assert.Null(user.LockoutEnd);
            end = DateTime.UtcNow.AddSeconds(1);
            arrangedBan.BannedUntil = end;
            await arrange.SaveChangesAsync();
        }
        var remaining = end - DateTime.UtcNow + TimeSpan.FromMilliseconds(100);
        if (remaining > TimeSpan.Zero)
            await Task.Delay(remaining);

        // Act
        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = target.UserName, Password = target.Password });

        // Assert
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var stale = Environment.CreateBearerClient(old);
        using var read = await stale.GetAsync("/api/games");
        await HttpAssert.ProblemAsync(read, HttpStatusCode.Unauthorized);
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = old.RefreshToken });
        await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        using var lift = await staff.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = target.Id });
        await HttpAssert.ProblemAsync(lift, HttpStatusCode.BadRequest);
        var history = await staff.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans?UserId=" + target.Id);
        Assert.NotNull(history);
        var item = Assert.Single(history.Items);
        Assert.False(item.IsActive);
        Assert.Null(item.UnbannedAt);
        Assert.Null(item.UnbannedByEmail);
        Assert.Null(item.UnbanReason);
        await using var db = Environment.CreateDbContext();
        var row = await db.UserBans.AsNoTracking().SingleAsync();
        Assert.Equal(end, row.BannedUntil!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Equal("expires", row.Reason);
        Assert.Null(row.UnbannedAt);
        Assert.Null(row.UnbannedByUserId);
        Assert.Null(row.UnbanReason);
        var storedUser = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Null(storedUser.LockoutEnd);
    }
}
