using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Roles;

public sealed class AssignmentTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);

    [Theory]
    [InlineData("Admin", "User")]
    [InlineData("Moderator", "User")]
    [InlineData("User", "Moderator")]
    public async Task AssignRole_OnMissingMembership_AddsOnlyRequestedRoleAndRejectsDuplicate(string added, string existing)
    {
        // Arrange
        var target = await Environment.CreateActorAsync(existing);
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var request = new AssignRoleRequest { UserName = target.UserName.ToUpperInvariant(), Role = added };

        // Act
        using var response = await admin.PostAsJsonAsync("/api/admin/assign-role", request);
        using var duplicate = await admin.PostAsJsonAsync("/api/admin/assign-role", request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await HttpAssert.ProblemAsync(duplicate, HttpStatusCode.Conflict);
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
        using var response = await client.PostAsJsonAsync("/api/admin/assign-role", new AssignRoleRequest { UserName = target.UserName, Role = "Admin" });

        // Assert
        await HttpAssert.ProblemAsync(response, status);
        await AssertUnchangedAsync(target, before);
    }

    [Theory]
    [InlineData("case")]
    [InlineData("spaces")]
    [InlineData("missing-role")]
    [InlineData("missing-name")]
    [InlineData("nul-role")]
    [InlineData("nul-name")]
    [InlineData("long-role")]
    [InlineData("long-name")]
    public async Task AssignRole_OnInvalidMappedInput_RejectsBeforeMembershipWrite(string category)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var request = new AssignRoleRequest { UserName = target.UserName, Role = "Moderator" };
        switch (category)
        {
            case "case": request.Role = "moderator"; break;
            case "spaces": request.Role = " Moderator "; break;
            case "missing-role": request.Role = ""; break;
            case "missing-name": request.UserName = ""; break;
            case "nul-role": request.Role = "Moderator\0"; break;
            case "nul-name": request.UserName += "\0"; break;
            case "long-role": request.Role = new string('x', 257); break;
            case "long-name": request.UserName = new string('x', 257); break;
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);

        // Act
        using var response = await admin.PostAsJsonAsync("/api/admin/assign-role", request);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        await AssertUnchangedAsync(target, before);
    }

    [Fact]
    public async Task AssignRole_OnMissingTarget_ReturnsNotFound()
    {
        // Arrange
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var baseline = Environment.CreateDbContext();
        int count = await baseline.UserRoles.CountAsync();

        // Act
        using var response = await admin.PostAsJsonAsync("/api/admin/assign-role", new AssignRoleRequest
        {
            UserName = "missing_" + Guid.NewGuid().ToString("N"),
            Role = "Moderator"
        });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(count, await db.UserRoles.AsNoTracking().CountAsync());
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
        using var assigned = await admin.PostAsJsonAsync("/api/admin/assign-role", new AssignRoleRequest { UserName = target.UserName, Role = "Moderator" });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        await using (var db = Environment.CreateDbContext())
        {
            var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
            Assert.True(before.SecurityStamp == after.SecurityStamp);
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == target.Id)).RevokedAt);
        }
        using var oldRead = await oldClient.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, oldRead.StatusCode);
        using var oldWrite = await oldClient.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "denied" });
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
        using var created = await freshClient.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "new membership" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        await using var verification = Environment.CreateDbContext();
        Assert.Equal("new membership", (await verification.GameSystems.AsNoTracking().SingleAsync()).Name);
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
        using var response = await admin.PostAsJsonAsync("/api/admin/assign-role", new AssignRoleRequest { UserName = target.UserName, Role = "Moderator" });
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await AssertUnchangedAsync(target, before);
    }

    private async Task AssertUnchangedAsync(TestActor target, AppUser before)
    {
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.WriteRevision, after.WriteRevision);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.Equal(before.UserName, after.UserName);
        Assert.Equal(before.Email, after.Email);
        Assert.Equal("User", await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id)
            .Join(db.Roles, link => link.RoleId, role => role.Id, (_, role) => role.Name).SingleAsync());
    }
}
