using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Roles;

public sealed class AccountRoleWriteTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);

    [Fact]
    public async Task AssignRole_OnOverlappingDuplicate_CommitsExactlyOneMembership()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.Admin);
        var target = await Environment.CreateActorAsync(AppRoles.User);
        var auth = await Environment.LoginAsync(actor);
        using var leftClient = Environment.CreateBearerClient(auth);
        using var rightClient = Environment.CreateBearerClient(auth);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        var gate = new AsyncGate(2);
        int arrivals = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == target.Id
            && x.State == EntityState.Modified) && Interlocked.Increment(ref arrivals) <= 2
            ? gate.EnterAsync() : Task.CompletedTask;
        var request = new AssignRoleRequest { UserName = target.UserName, Role = AppRoles.Moderator };

        // Act
        var left = leftClient.PostAsJsonAsync("/api/admin/assign-role", request);
        var right = rightClient.PostAsJsonAsync("/api/admin/assign-role", request);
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
        using var first = await left;
        using var second = await right;

        // Assert
        Assert.Equal(new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict },
            new[] { first.StatusCode, second.StatusCode }.Order());
        Assert.True(arrivals >= 2);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.UserRoles.CountAsync(x => x.UserId == target.Id));
        Assert.Single(await db.UserRoles.Where(x => x.UserId == target.Id && x.Role.Name == AppRoles.Moderator).ToListAsync());
        Assert.True(before.SecurityStamp == (await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id)).SecurityStamp);
    }

    [Fact]
    public async Task AssignRole_OnOverlappingDeletion_DoesNotRecreateAccountMembership()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.Admin);
        var target = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var deleting = await Environment.CreateAuthenticatedClientAsync(AppRoles.Admin);
        var gate = new AsyncGate();
        int arrivals = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == target.Id
            && x.State == EntityState.Modified) && Interlocked.Increment(ref arrivals) == 1
            ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var assigning = client.PostAsJsonAsync("/api/admin/assign-role", new AssignRoleRequest
        {
            UserName = target.UserName,
            Role = AppRoles.Moderator
        });
        try
        {
            await gate.Arrived;
            Assert.False(assigning.IsCompleted);
            using var deleted = await deleting.DeleteAsync("/api/users/" + target.Id);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.False(assigning.IsCompleted);
        }
        finally
        {
            gate.Release();
        }
        using var response = await assigning;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.Users.AnyAsync(x => x.Id == target.Id));
        Assert.Empty(await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync());
    }

    [Fact]
    public async Task AssignRole_OnActorAuthorityChangedDuringAttempt_ReloadsAndDeniesWithoutMembership()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.Admin);
        var target = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        var gate = new AsyncGate();
        int arrivals = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == target.Id
            && x.State == EntityState.Modified) && Interlocked.Increment(ref arrivals) == 1
            ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var assigning = client.PostAsJsonAsync("/api/admin/assign-role", new AssignRoleRequest
        {
            UserName = target.UserName,
            Role = AppRoles.Moderator
        });
        try
        {
            await gate.Arrived;
            Assert.False(assigning.IsCompleted);
            await Environment.WithIdentityAsync(async manager =>
            {
                var user = await manager.FindByIdAsync(actor.Id);
                Assert.NotNull(user);
                Assert.True((await manager.RemoveFromRoleAsync(user, AppRoles.Admin)).Succeeded);
            });
        }
        finally
        {
            gate.Release();
        }
        using var response = await assigning;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        await using var db = Environment.CreateDbContext();
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync());
        Assert.False(await db.UserRoles.Where(x => x.UserId == target.Id)
            .AnyAsync(x => x.Role.Name == AppRoles.Moderator));
    }
}
