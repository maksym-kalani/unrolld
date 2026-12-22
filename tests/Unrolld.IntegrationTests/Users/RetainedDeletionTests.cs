using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystemReview;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class RetainedDeletionTests : IntegrationTestBase
{
    private readonly QueryProbe _query = new();
    private readonly SaveProbe _save = new();
    private readonly CommitProbe _commit = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_query);
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_commit);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task DeleteSelf_OnTakenReplacementCandidates_ChecksBeforeCleanupAndStopsAtThree(int collisions)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        var other = await Environment.CreateActorAsync(AppRoles.User);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var candidates = new HashSet<string>(StringComparer.Ordinal);
        int targetWrites = 0;
        _save.BeforeSave = db =>
        {
            if (db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id && x.State == EntityState.Modified))
                Interlocked.Increment(ref targetWrites);
            return Task.CompletedTask;
        };
        _query.BeforeCommand = async command =>
        {
            string? normalized = command.Parameters.Cast<System.Data.Common.DbParameter>()
                .Select(parameter => parameter.Value as string)
                .FirstOrDefault(value => value?.StartsWith("DELETED-USER-", StringComparison.Ordinal) == true);
            if (normalized is null || !candidates.Add(normalized) || candidates.Count > collisions)
                return;
            Assert.Equal(0, targetWrites);
            await using var arrange = Environment.CreateDbContext();
            var taken = await arrange.Users.SingleAsync(x => x.Id == other.Id);
            taken.UserName = normalized.ToLowerInvariant();
            taken.NormalizedUserName = normalized;
            await arrange.SaveChangesAsync();
        };

        // Act
        using var response = await client.DeleteAsync("/api/users/me");
        _query.BeforeCommand = null;
        _save.BeforeSave = null;

        // Assert
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(collisions == 3 ? 3 : 2, candidates.Count);
        var takenName = (await db.Users.AsNoTracking().SingleAsync(x => x.Id == other.Id)).UserName;
        if (collisions == 3)
        {
            await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
            Assert.Equal(0, targetWrites);
            Assert.True(System.Text.Json.JsonSerializer.Serialize(before) == System.Text.Json.JsonSerializer.Serialize(after));
            Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
        }
        else
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.NotNull(after.DeletedAt);
            Assert.NotEqual(takenName, after.UserName);
            Assert.Matches("^deleted-user-[a-z0-9]{8}$", after.UserName!);
        }
    }

    [Fact]
    public async Task DeleteSelf_OnNativeNameCollisionAfterLookup_RollsBackWithoutOperationRetry()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        var other = await Environment.CreateActorAsync(AppRoles.User);
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateBearerClient(auth);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        int writes = 0;
        int startsBefore = _commit.StartedTransactions;
        _save.BeforeSave = async db =>
        {
            var entry = db.ChangeTracker.Entries<AppUser>().FirstOrDefault(x => x.Entity.Id == actor.Id
                && x.State == EntityState.Modified && x.Entity.UserName!.StartsWith("deleted-user-", StringComparison.Ordinal));
            if (entry is null || Interlocked.Increment(ref writes) > 1)
                return;
            await using var arrange = Environment.CreateDbContext();
            var taken = await arrange.Users.SingleAsync(x => x.Id == other.Id);
            taken.UserName = entry.Entity.UserName;
            taken.NormalizedUserName = entry.Entity.NormalizedUserName;
            await arrange.SaveChangesAsync();
        };

        // Act
        using var response = await client.DeleteAsync("/api/users/me");
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(1, writes);
        Assert.Equal(1, _commit.StartedTransactions - startsBefore);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(System.Text.Json.JsonSerializer.Serialize(before) == System.Text.Json.JsonSerializer.Serialize(after));
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
        using var bearer = await client.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, bearer.StatusCode);
    }

    [Theory]
    [InlineData("roles")]
    [InlineData("claims")]
    [InlineData("logins")]
    [InlineData("password")]
    [InlineData("final")]
    public async Task DeleteSelf_OnCleanupConflict_RollsBackAllEarlierIdentityWrites(string failure)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.True((await manager.AddClaimAsync(user, new System.Security.Claims.Claim("private", actor.Email))).Succeeded);
            Assert.True((await manager.AddLoginAsync(user, new Microsoft.AspNetCore.Identity.UserLoginInfo("provider", actor.Email, actor.UserName))).Succeeded);
            Assert.True((await manager.SetAuthenticationTokenAsync(user, "provider", "key", "secret")).Succeeded);
        });
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateBearerClient(auth);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        int failures = 0;
        _save.BeforeSave = db =>
        {
            bool matching = failure switch
            {
                "roles" => db.ChangeTracker.Entries<AppUserRole>().Any(x => x.State == EntityState.Deleted),
                "claims" => db.ChangeTracker.Entries<Microsoft.AspNetCore.Identity.IdentityUserClaim<string>>().Any(x => x.State == EntityState.Deleted),
                "logins" => db.ChangeTracker.Entries<Microsoft.AspNetCore.Identity.IdentityUserLogin<string>>().Any(x => x.State == EntityState.Deleted),
                "password" => db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id && x.Entity.PasswordHash == null),
                _ => db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == actor.Id && x.Entity.Email == null)
            };
            if (matching)
            {
                Interlocked.Increment(ref failures);
                throw new DbUpdateConcurrencyException("cleanup-conflict");
            }
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.DeleteAsync("/api/users/me");
        _save.BeforeSave = null;

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(1, failures);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(System.Text.Json.JsonSerializer.Serialize(before) == System.Text.Json.JsonSerializer.Serialize(after));
        Assert.Single(await db.UserRoles.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Single(await db.UserClaims.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Single(await db.UserLogins.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Equal("secret", (await db.UserTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).Value);
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }

    [Fact]
    public async Task DeleteSelf_OnAccountWithReviews_RetainsOriginalIdResourcesAndRating()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync(AppRoles.User);
        var reader = await Environment.CreateActorAsync(AppRoles.User);
        var auth = await Environment.LoginAsync(actor);
        string resetToken = await Unrolld.IntegrationTests.Auth.RecoveryTests.ResetTokenAsync(Environment, actor);
        using var client = Environment.CreateBearerClient(auth);
        using var other = Environment.CreateBearerClient(await Environment.LoginAsync(reader));
        var systemId = Guid.NewGuid();
        var hiddenId = Guid.NewGuid();
        var reviewId = Guid.NewGuid();
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.GameSystems.AddRange(
                new GameSystem { Id = systemId, Name = "Retained system", CreatedAt = DateTime.UnixEpoch },
                new GameSystem { Id = hiddenId, Name = "Hidden system", CreatedAt = DateTime.UnixEpoch, DeletedAt = DateTime.UnixEpoch });
            arrange.GameSystemReviews.Add(new GameSystemReview
            {
                Id = Guid.NewGuid(),
                GameSystemId = hiddenId,
                AuthorId = actor.Id,
                Rating = 5,
                Text = "Hidden review content",
                CreatedAt = DateTime.UnixEpoch
            });
            arrange.GameSystemReviews.Add(new GameSystemReview
            {
                Id = reviewId,
                GameSystemId = systemId,
                AuthorId = actor.Id,
                Rating = 4,
                Text = "Unchanged review content",
                CreatedAt = DateTime.UnixEpoch
            });
            await arrange.SaveChangesAsync();
        }

        // Act
        using var response = await client.DeleteAsync("/api/users/me");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        var deleted = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.NotNull(deleted.DeletedAt);
        Assert.Matches("^deleted-user-[a-z0-9]{8}$", deleted.UserName!);
        Assert.Equal(deleted.UserName!.ToUpperInvariant(), deleted.NormalizedUserName);
        Assert.Null(deleted.Email);
        Assert.Null(deleted.NormalizedEmail);
        Assert.Null(deleted.PasswordHash);
        Assert.Empty(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Empty(await db.UserRoles.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        var review = await db.GameSystemReviews.AsNoTracking().SingleAsync(x => x.Id == reviewId);
        Assert.Equal(2, await db.GameSystems.IgnoreQueryFilters().CountAsync());
        Assert.Equal(2, await db.GameSystemReviews.CountAsync(x => x.AuthorId == actor.Id));
        var hidden = await db.GameSystemReviews.AsNoTracking().SingleAsync(x => x.GameSystemId == hiddenId);
        Assert.Equal((5, "Hidden review content"), (hidden.Rating, hidden.Text));
        using var hiddenRead = await other.GetAsync($"/api/game-systems/{hiddenId}/reviews");
        await HttpAssert.ProblemAsync(hiddenRead, HttpStatusCode.NotFound);
        Assert.Equal((reviewId, systemId, actor.Id, 4, "Unchanged review content", DateTime.UnixEpoch),
            (review.Id, review.GameSystemId, review.AuthorId, review.Rating, review.Text, review.CreatedAt));
        var reviews = await other.GetFromJsonAsync<PagedResponse<GameSystemReviewResponse>>($"/api/game-systems/{systemId}/reviews");
        Assert.NotNull(reviews);
        Assert.Equal(actor.Id, Assert.Single(reviews.Items).AuthorId);
        Assert.Equal(1, reviews.TotalCount);
        using var bearer = await client.GetAsync("/api/game-systems");
        await HttpAssert.ProblemAsync(bearer, HttpStatusCode.Unauthorized);
        using var anonymous = Environment.CreateClient();
        using var login = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = deleted.UserName, Password = actor.Password });
        await HttpAssert.ProblemAsync(login, HttpStatusCode.Unauthorized);
        using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        using var reset = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = resetToken,
            NewPassword = "New-password1!"
        });
        await HttpAssert.ProblemAsync(reset, HttpStatusCode.BadRequest);
        int noticesBefore = Environment.Logs.Entries.Count(entry => entry.Category.EndsWith("ConsoleNotificationService", StringComparison.Ordinal));
        using var recovery = await anonymous.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = actor.Email });
        Assert.Equal(HttpStatusCode.OK, recovery.StatusCode);
        Assert.Equal(noticesBefore, Environment.Logs.Entries.Count(entry => entry.Category.EndsWith("ConsoleNotificationService", StringComparison.Ordinal)));
    }
}
