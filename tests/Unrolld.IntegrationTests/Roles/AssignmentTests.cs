using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Unrolld.Business.Constants;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Game;
using Unrolld.Business.Services;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Roles;

public sealed class AssignmentTests : IntegrationTestBase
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
    public async Task AssignRole_OnResourcePut_CreatesMembershipAndAcceptsRepeatedRequest()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var actor = await Environment.CreateActorAsync("Admin");
        using var admin = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await Environment.LoginAsync(target);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(user => user.Id == target.Id);
        var credentials = await baseline.RefreshTokens.AsNoTracking().Where(token => token.UserId == target.Id)
            .Select(token => new { token.Id, token.ExpiresAt, token.RevokedAt, token.RevokeReason }).ToListAsync();
        var path = $"/api/users/{target.Id}/roles/Moderator";
        var startedAt = DateTime.UtcNow;

        // Act
        using var created = await admin.PutAsync(path, null);
        _save.BeforeSave = _ => throw new InvalidOperationException("unexpected-duplicate-write");
        using var repeated = await admin.PutAsync(path, null);
        _save.BeforeSave = null;

        // Assert
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(path, created.Headers.Location?.PathAndQuery);
        Assert.Empty(await created.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NoContent, repeated.StatusCode);
        Assert.Null(repeated.Headers.Location);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.UserRoles.CountAsync(x => x.UserId == target.Id));
        var outcomes = Environment.Logs.Entries.Where(entry =>
            entry.Category == "Unrolld.Business.Services.AuthService" && entry.Level == LogLevel.Information
            && entry.State.Any(property => property.Key == "Operation" && Equals(property.Value, "AssignRoleAsync")))
            .ToArray();
        Assert.Collection(outcomes,
            entry => Assert.Contains(entry.State, property => property.Key == "Outcome" && Equals(property.Value, "Succeeded")),
            entry => Assert.Contains(entry.State, property => property.Key == "Outcome" && Equals(property.Value, "Unchanged")));
        Assert.All(outcomes, entry => Assert.All(entry.State, property =>
            Assert.True(property.Key is "Operation" or "Outcome" or "{OriginalFormat}")));
        var after = await db.Users.AsNoTracking().SingleAsync(user => user.Id == target.Id);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(credentials, await db.RefreshTokens.AsNoTracking().Where(token => token.UserId == target.Id)
            .Select(token => new { token.Id, token.ExpiresAt, token.RevokedAt, token.RevokeReason }).ToListAsync());
        var audit = await db.RoleAssignmentAudits.AsNoTracking().SingleAsync();
        Assert.True(audit.Id > 0);
        Assert.Equal(actor.Id, audit.ActorUserId);
        Assert.Equal(target.Id, audit.TargetUserId);
        Assert.Equal("Moderator", audit.Role);
        Assert.Equal(DateTimeKind.Utc, audit.AssignedAt.Kind);
        Assert.InRange(audit.AssignedAt, startedAt.AddMilliseconds(-1), DateTime.UtcNow);
        Assert.Empty(await db.Notifications.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AssignRole_OnAuditOrCommitFailure_RollsBackMembershipAndAudit(bool failCommit)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        _save.BeforeSave = db => !failCommit && db.ChangeTracker.Entries<RoleAssignmentAudit>()
            .Any(entry => entry.State == EntityState.Added)
            ? throw new InvalidOperationException("injected-audit-failure") : Task.CompletedTask;
        _commit.Fail = failCommit;

        // Act
        using var response = await admin.PutAsync($"/api/users/{target.Id}/roles/Moderator", null);
        _save.BeforeSave = null;
        _commit.Fail = false;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await AssertUnchangedAsync(target, before);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RoleAssignmentAudits.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("Admin", "User")]
    [InlineData("Moderator", "User")]
    [InlineData("User", "Moderator")]
    public async Task AssignRole_OnMissingMembership_AddsOnlyRequestedRoleAndAcceptsDuplicate(string added, string existing)
    {
        // Arrange
        var target = await Environment.CreateActorAsync(existing);
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var request = new AssignRoleRequest { UserId = target.Id, Role = added };

        // Act
        using var response = await admin.PutAsync(RolePath(request), null);
        using var duplicate = await admin.PutAsync(RolePath(request), null);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NoContent, duplicate.StatusCode);
        await using var db = Environment.CreateDbContext();
        var roles = await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id)
            .Join(db.Roles, link => link.RoleId, role => role.Id, (_, role) => role.Name).ToListAsync();
        Assert.Equal(2, roles.Count);
        Assert.Contains(existing, roles);
        Assert.Contains(added, roles);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("User", HttpStatusCode.Forbidden)]
    [InlineData("Moderator", HttpStatusCode.Forbidden)]
    [InlineData("", HttpStatusCode.Forbidden)]
    public async Task AssignRole_OnUnauthorizedCaller_DeniesWithoutMembershipWrites(string? role, HttpStatusCode status)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateRoleClientAsync(role);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);

        // Act
        using var response = await client.PutAsync($"/api/users/{target.Id}/roles/Admin", null);

        // Assert
        await HttpAssert.ProblemAsync(response, status);
        await AssertUnchangedAsync(target, before);
    }

    [Theory]
    [InlineData("case")]
    [InlineData("spaces")]
    [InlineData("missing-role")]
    [InlineData("long-role")]
    public async Task AssignRole_OnInvalidMappedInput_RejectsBeforeMembershipWrite(string category)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var request = new AssignRoleRequest { UserId = target.Id, Role = "Moderator" };
        switch (category)
        {
            case "case": request.Role = "moderator"; break;
            case "spaces": request.Role = " Moderator "; break;
            case "missing-role": request.Role = ""; break;
            case "long-role": request.Role = new string('x', 257); break;
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);

        // Act
        using var response = await admin.PutAsync(RolePath(request), null);

        // Assert
        await HttpAssert.ProblemAsync(response, category == "missing-role" ? HttpStatusCode.NotFound : HttpStatusCode.BadRequest);
        await AssertUnchangedAsync(target, before);
    }

    [Fact]
    public async Task AssignRole_OnMissingTarget_ReturnsNotFound()
    {
        // Arrange
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var baseline = Environment.CreateDbContext();
        var memberships = await baseline.UserRoles.AsNoTracking().OrderBy(link => link.UserId).ThenBy(link => link.RoleId)
            .Select(link => new { link.UserId, link.RoleId }).ToListAsync();

        // Act
        using var response = await admin.PutAsync($"/api/users/{long.MaxValue}/roles/Moderator", null);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(string.Format(CultureInfo.InvariantCulture, StringConstants.UserNotFound, long.MaxValue),
            problem.RootElement.GetProperty("detail").GetString());
        await using var db = Environment.CreateDbContext();
        Assert.Equal(memberships, await db.UserRoles.AsNoTracking().OrderBy(link => link.UserId).ThenBy(link => link.RoleId)
            .Select(link => new { link.UserId, link.RoleId }).ToListAsync());
    }

    [Theory]
    [InlineData("login")]
    [InlineData("refresh")]
    public async Task AssignRole_OnSuccess_PreservesOldCredentialsAndAppliesMembershipOnNewIssuance(string issuance)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(target);
        using var oldClient = Environment.CreateBearerClient(auth);
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);

        // Act
        using var assigned = await admin.PutAsync($"/api/users/{target.Id}/roles/Moderator", null);

        // Assert
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        await using (var db = Environment.CreateDbContext())
        {
            var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
            Assert.True(before.SecurityStamp == after.SecurityStamp);
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == target.Id)).RevokedAt);
        }
        using var oldRead = await oldClient.GetAsync("/api/games");
        Assert.Equal(HttpStatusCode.OK, oldRead.StatusCode);
        using var oldWrite = await oldClient.PostAsJsonAsync("/api/games", new CreateGameRequest { Name = "denied" });
        await HttpAssert.ProblemAsync(oldWrite, HttpStatusCode.Forbidden);
        AuthResponse? fresh;
        if (issuance == "login")
            fresh = await Environment.LoginAsync(target);
        else
        {
            using var anonymous = Environment.CreateClient();
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
            fresh = await refresh.Content.ReadFromJsonAsync<AuthResponse>();
        }
        Assert.NotNull(fresh);
        using var freshClient = Environment.CreateBearerClient(fresh);
        using var created = await freshClient.PostAsJsonAsync("/api/games", new CreateGameRequest { Name = "new membership" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        await using var verification = Environment.CreateDbContext();
        Assert.Equal("new membership", (await verification.Games.AsNoTracking().SingleAsync()).Name);
    }

    [Fact]
    public async Task AssignRole_OnMembershipPersistenceFailure_DoesNotAddMembership()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        _save.BeforeSave = db => db.ChangeTracker.Entries<AppUserRole>().Any(x => x.State == EntityState.Added)
            ? throw new InvalidOperationException("injected-membership-failure") : Task.CompletedTask;

        // Act
        using var response = await admin.PutAsync($"/api/users/{target.Id}/roles/Moderator", null);
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await AssertUnchangedAsync(target, before);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RoleAssignmentAudits.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("Moderator")]
    [InlineData("Admin")]
    public async Task AssignRole_OnConcurrentAdditions_CommitsOneAuditedAdditionAndReturnsSafeConflict(string secondRole)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var actor = await Environment.CreateActorAsync("Admin");
        var auth = await Environment.LoginAsync(actor);
        using var first = Environment.CreateBearerClient(auth);
        using var second = Environment.CreateBearerClient(auth);
        var gate = new AsyncGate(2);
        _save.BeforeSave = db => db.ChangeTracker.Entries<AppUserRole>()
            .Any(entry => entry.State == EntityState.Added) ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var left = first.PutAsync($"/api/users/{target.Id}/roles/Moderator", null);
        var right = second.PutAsync($"/api/users/{target.Id}/roles/{secondRole}", null);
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
        using var leftResponse = await left;
        using var rightResponse = await right;
        _save.BeforeSave = null;

        // Assert
        var winnerIsLeft = leftResponse.StatusCode == HttpStatusCode.Created;
        Assert.Equal(HttpStatusCode.Created, winnerIsLeft ? leftResponse.StatusCode : rightResponse.StatusCode);
        var conflict = winnerIsLeft ? rightResponse : leftResponse;
        await HttpAssert.ProblemAsync(conflict, HttpStatusCode.Conflict);
        using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        Assert.Equal(StringConstants.AccountChangedConcurrently, problem.RootElement.GetProperty("detail").GetString());
        if (secondRole == "Moderator")
        {
            var diagnostic = Assert.Single(Environment.Logs.Entries, entry =>
                entry.Category == typeof(AuthService).FullName && entry.Level == LogLevel.Warning);
            var original = Assert.IsType<DbUpdateException>(diagnostic.Exception);
            var provider = Assert.IsType<PostgresException>(original.GetBaseException());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, provider.SqlState);
            Assert.Equal("PK_AspNetUserRoles", provider.ConstraintName);
            Assert.False(string.IsNullOrWhiteSpace(original.StackTrace));
            Assert.False(string.IsNullOrWhiteSpace(provider.StackTrace));
            Assert.Equal("Role assignment encountered a concurrent account change", diagnostic.Message);
            Assert.DoesNotContain(provider.SqlState, problem.RootElement.GetRawText());
            Assert.DoesNotContain("PK_AspNetUserRoles", problem.RootElement.GetRawText());
        }
        await using var db = Environment.CreateDbContext();
        var roles = await db.UserRoles.AsNoTracking().Where(link => link.UserId == target.Id)
            .Join(db.Roles, link => link.RoleId, role => role.Id, (_, role) => role.Name).ToListAsync();
        Assert.Equal(2, roles.Count);
        Assert.Contains("User", roles);
        var audit = await db.RoleAssignmentAudits.AsNoTracking().SingleAsync();
        Assert.Equal(actor.Id, audit.ActorUserId);
        Assert.Equal(target.Id, audit.TargetUserId);
        Assert.Equal(winnerIsLeft ? "Moderator" : secondRole, audit.Role);
        Assert.Contains(audit.Role, roles);
        using var repeated = await first.PutAsync($"/api/users/{target.Id}/roles/{audit.Role}", null);
        Assert.Equal(HttpStatusCode.NoContent, repeated.StatusCode);
        Assert.Single(await db.RoleAssignmentAudits.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AssignRole_OnParticipantDeletion_RetainsOriginalAuditIds(bool deleteActor)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var actor = await Environment.CreateActorAsync("Admin", "User");
        using var admin = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var deletingAdmin = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var assigned = await admin.PutAsync($"/api/users/{target.Id}/roles/Moderator", null);
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        var participantId = deleteActor ? actor.Id : target.Id;
        if (deleteActor)
        {
            using var denied = await deletingAdmin.DeleteAsync($"/api/users/{actor.Id}");
            await HttpAssert.ProblemAsync(denied, HttpStatusCode.Forbidden);
            await Environment.WithIdentityAsync(async manager =>
            {
                var formerAdmin = await manager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture));
                Assert.NotNull(formerAdmin);
                Assert.True((await manager.RemoveFromRoleAsync(formerAdmin, AppRoles.Admin)).Succeeded);
            });
        }

        // Act
        using var deletion = await deletingAdmin.DeleteAsync($"/api/users/{participantId}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        await using var db = Environment.CreateDbContext();
        var audit = await db.RoleAssignmentAudits.AsNoTracking().SingleAsync();
        Assert.Equal(actor.Id, audit.ActorUserId);
        Assert.Equal(target.Id, audit.TargetUserId);
        var participant = await db.Users.AsNoTracking().SingleAsync(user => user.Id == participantId);
        Assert.NotNull(participant.DeletedAt);
        Assert.StartsWith("deleted-user-", participant.UserName);
    }

    [Fact]
    public async Task AssignRole_OnLegacyRoute_ReturnsNotFound()
    {
        // Arrange
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");

        // Act
        using var response = await admin.PostAsJsonAsync("/api/admin/assign-role", new { UserName = "unused", Role = "Admin" });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
    }

    private static string RolePath(AssignRoleRequest request) =>
        $"/api/users/{request.UserId}/roles/{Uri.EscapeDataString(request.Role)}";

    private async Task AssertUnchangedAsync(TestActor target, User before)
    {
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.True(before.ConcurrencyStamp == after.ConcurrencyStamp);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.Equal(before.DeletedAt, after.DeletedAt);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(before.UserName, after.UserName);
        Assert.Equal(before.Email, after.Email);
        Assert.Equal("User", await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id)
            .Join(db.Roles, link => link.RoleId, role => role.Id, (_, role) => role.Name).SingleAsync());
    }
}
