using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Game;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Roles;

public sealed class AssignmentTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);

    [Fact]
    public async Task AssignRole_OnResourcePut_CreatesMembershipAndAcceptsRepeatedRequest()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var path = $"/api/users/{target.Id}/roles/Moderator";

        // Act
        using var created = await admin.PutAsync(path, null);
        using var repeated = await admin.PutAsync(path, null);

        // Assert
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(path, created.Headers.Location?.PathAndQuery);
        Assert.Empty(await created.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NoContent, repeated.StatusCode);
        Assert.Null(repeated.Headers.Location);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.UserRoles.CountAsync(x => x.UserId == target.Id));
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
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.Equal(before.UserName, after.UserName);
        Assert.Equal(before.Email, after.Email);
        Assert.Equal("User", await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id)
            .Join(db.Roles, link => link.RoleId, role => role.Id, (_, role) => role.Name).SingleAsync());
    }
}
