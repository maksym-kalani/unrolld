using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class ConcurrentCredentialTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);

    [Theory]
    [InlineData("ban")]
    [InlineData("deleted")]
    [InlineData("lockout")]
    public async Task Refresh_OnRestrictionChangedWithoutRevocation_RechecksEligibilityOnRetry(string restriction)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateClient();
        var overlap = new SaveOverlap(actor.Id);
        _save.BeforeSave = overlap.BeforeSaveAsync;

        // Act
        var pending = client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        try
        {
            await overlap.FirstArrived;
            await using var scope = Environment.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            if (restriction == "deleted")
                user.DeletedAt = DateTime.UtcNow;
            else if (restriction == "lockout")
                user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            else
                db.UserBans.Add(new UserBan { Id = Guid.NewGuid(), UserId = actor.Id, BannedAt = DateTime.UtcNow, Reason = "retry-ban" });
            Assert.True((await manager.UpdateAsync(user)).Succeeded);
            await overlap.SecondArrived;
            Assert.False(pending.IsCompleted);
        }
        finally
        {
            overlap.Release();
        }
        using var result = await pending;
        _save.BeforeSave = null;

        // Assert
        Assert.Equal(2, overlap.Participants);
        await HttpAssert.ProblemAsync(result, HttpStatusCode.Unauthorized);
        await using var verify = Environment.CreateDbContext();
        Assert.Null((await verify.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }

    [Theory]
    [InlineData("login")]
    [InlineData("refresh")]
    public async Task Issue_OnStampChangeDuringOverlappingAttempt_DoesNotAuthorizeRetryWithNewStamp(string operation)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        using var client = Environment.CreateClient();
        var overlap = new SaveOverlap(actor.Id);
        _save.BeforeSave = overlap.BeforeSaveAsync;

        // Act
        var pending = operation == "login"
            ? client.PostAsJsonAsync("/api/auth/login", new LoginRequest { UserName = actor.UserName, Password = actor.Password })
            : client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        try
        {
            await overlap.FirstArrived;
            await Environment.WithIdentityAsync(async manager =>
            {
                var user = await manager.FindByIdAsync(actor.Id);
                Assert.NotNull(user);
                Assert.True((await manager.UpdateSecurityStampAsync(user)).Succeeded);
            });
            await overlap.SecondArrived;
            Assert.False(pending.IsCompleted);
        }
        finally
        {
            overlap.Release();
        }
        using var result = await pending;
        _save.BeforeSave = null;

        // Assert
        Assert.Equal(2, overlap.Participants);
        await HttpAssert.ProblemAsync(result, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Single(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync());
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == actor.Id)).RevokedAt);
    }

    [Theory]
    [InlineData("logout")]
    [InlineData("replay")]
    public async Task Terminate_OnOverlappingRotation_RetriesAgainstCommittedReplacement(string operation)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        var current = original;
        using var client = Environment.CreateClient();
        if (operation == "replay")
        {
            using var rotation = await client.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = original.RefreshToken });
            Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
            current = (await rotation.Content.ReadFromJsonAsync<AuthResponse>())!;
            Assert.NotNull(current);
        }
        using var bearer = Environment.CreateBearerClient(current);
        var overlap = new SaveOverlap(actor.Id);
        _save.BeforeSave = overlap.BeforeSaveAsync;

        // Act
        var pending = operation == "logout"
            ? bearer.PostAsync("/api/auth/revoke", null)
            : client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original.RefreshToken });
        AuthResponse replacement;
        try
        {
            await overlap.FirstArrived;
            using var rotation = await client.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = current.RefreshToken });
            await overlap.SecondArrived;
            Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
            replacement = (await rotation.Content.ReadFromJsonAsync<AuthResponse>())!;
            Assert.NotNull(replacement);
            Assert.False(pending.IsCompleted);
        }
        finally
        {
            overlap.Release();
        }
        using var result = await pending;
        _save.BeforeSave = null;

        // Assert
        Assert.Equal(2, overlap.Participants);
        Assert.Equal(operation == "logout" ? HttpStatusCode.NoContent : HttpStatusCode.Unauthorized, result.StatusCode);
        using var terminated = Environment.CreateBearerClient(replacement);
        using var read = await terminated.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = replacement.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.All(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync(),
            token => Assert.NotNull(token.RevokedAt));
    }

    [Theory]
    [InlineData("logout", true)]
    [InlineData("logout", false)]
    [InlineData("replay", true)]
    [InlineData("replay", false)]
    public async Task Login_OnOverlappingTermination_RespectsCommittedCutoff(string operation, bool loginFirst)
    {
        var actor = await Environment.CreateActorAsync("User");
        var control = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        var second = await Environment.LoginAsync(actor);
        var unaffected = await Environment.LoginAsync(control);
        using var client = Environment.CreateClient();
        if (operation == "replay")
        {
            using var rotation = await client.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = original.RefreshToken });
            Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var countBefore = await baseline.RefreshTokens.CountAsync(x => x.UserId == actor.Id);
        using var bearer = Environment.CreateBearerClient(second);
        var overlap = new SaveOverlap(actor.Id);
        _save.BeforeSave = overlap.BeforeSaveAsync;
        Task<HttpResponseMessage> LoginAsync() => client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest { UserName = actor.UserName, Password = actor.Password });
        Task<HttpResponseMessage> TerminateAsync() => operation == "logout"
            ? bearer.PostAsync("/api/auth/revoke", null)
            : client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original.RefreshToken });

        AuthResponse? issued = null;
        var first = loginFirst ? LoginAsync() : TerminateAsync();
        try
        {
            await overlap.FirstArrived;
            var competing = loginFirst ? TerminateAsync() : LoginAsync();
            await overlap.SecondArrived;
            Assert.False(first.IsCompleted);
            using var completed = await competing;
            var terminationStatus = operation == "logout" ? HttpStatusCode.NoContent : HttpStatusCode.Unauthorized;
            Assert.Equal(loginFirst ? terminationStatus : HttpStatusCode.OK, completed.StatusCode);
            await using var cutoff = Environment.CreateDbContext();
            var user = await cutoff.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.Equal(loginFirst, before.SecurityStamp != user.SecurityStamp);
            Assert.Equal(countBefore + (loginFirst ? 0 : 1),
                await cutoff.RefreshTokens.CountAsync(x => x.UserId == actor.Id));
            if (loginFirst)
                Assert.False(await cutoff.RefreshTokens.AnyAsync(x => x.UserId == actor.Id && x.RevokedAt == null));
            else
                issued = await completed.Content.ReadFromJsonAsync<AuthResponse>();
        }
        finally
        {
            overlap.Release();
        }
        using var result = await first;
        _save.BeforeSave = null;

        Assert.Equal(2, overlap.Participants);
        Assert.Equal(loginFirst || operation == "replay" ? HttpStatusCode.Unauthorized : HttpStatusCode.NoContent,
            result.StatusCode);
        if (!loginFirst)
            Assert.NotNull(issued);
        await using var verify = Environment.CreateDbContext();
        Assert.False(before.SecurityStamp == (await verify.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp);
        Assert.Equal(countBefore + (loginFirst ? 0 : 1),
            await verify.RefreshTokens.CountAsync(x => x.UserId == actor.Id));
        Assert.False(await verify.RefreshTokens.AnyAsync(x => x.UserId == actor.Id && x.RevokedAt == null));
        foreach (var pair in issued is null ? new[] { original, second } : new[] { original, second, issued })
        {
            using var terminated = Environment.CreateBearerClient(pair);
            using var read = await terminated.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
            using var refresh = await client.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = pair.RefreshToken });
            Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        }
        using var controlBearer = Environment.CreateBearerClient(unaffected);
        using var controlRead = await controlBearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, controlRead.StatusCode);
    }

    [Theory]
    [InlineData("refresh")]
    [InlineData("logout")]
    [InlineData("replay")]
    [InlineData("ban")]
    public async Task Refresh_OnOverlappingCommittedTransition_RechecksOriginalProofBeforeIssuance(string transition)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        var proof = original;
        using var anonymous = Environment.CreateClient();
        if (transition == "replay")
        {
            using var rotation = await anonymous.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = original.RefreshToken });
            Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
            proof = (await rotation.Content.ReadFromJsonAsync<AuthResponse>())!;
            Assert.NotNull(proof);
        }
        using var other = transition == "ban"
            ? await Environment.CreateAuthenticatedClientAsync("Moderator")
            : Environment.CreateBearerClient(proof);
        var overlap = new SaveOverlap(actor.Id);
        _save.BeforeSave = overlap.BeforeSaveAsync;

        // Act
        var pending = anonymous.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = proof.RefreshToken });
        HttpResponseMessage completed;
        try
        {
            await overlap.FirstArrived;
            var competing = transition switch
            {
                "logout" => other.PostAsync("/api/auth/revoke", null),
                "ban" => other.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = actor.Id, Reason = "overlap" }),
                _ => other.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = original.RefreshToken })
            };
            await overlap.SecondArrived;
            Assert.False(pending.IsCompleted);
            completed = await competing;
        }
        finally
        {
            overlap.Release();
        }
        using var competingResponse = completed;
        using var result = await pending;
        _save.BeforeSave = null;

        // Assert
        Assert.Equal(2, overlap.Participants);
        Assert.Equal(transition switch
        {
            "refresh" => HttpStatusCode.OK,
            "replay" => HttpStatusCode.Unauthorized,
            _ => HttpStatusCode.NoContent
        }, competingResponse.StatusCode);
        await HttpAssert.ProblemAsync(result, HttpStatusCode.Unauthorized);
        if (transition == "refresh")
        {
            var winner = await competingResponse.Content.ReadFromJsonAsync<AuthResponse>();
            Assert.NotNull(winner);
            using var bearer = Environment.CreateBearerClient(winner);
            using var read = await bearer.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = winner.RefreshToken });
            Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        }
        await using var db = Environment.CreateDbContext();
        Assert.All(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync(),
            token => Assert.NotNull(token.RevokedAt));
    }
}
