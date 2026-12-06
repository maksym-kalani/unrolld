using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class CredentialMaintenanceTests : IntegrationTestBase
{
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);

    [Fact]
    public async Task Refresh_OnCleanupFailure_ReturnsCommittedPairAndRetriesMaintenanceOnLaterRotation()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        var staleId = await SeedExpiredAsync(actor.Id, 1);
        var fault = new InvalidOperationException("injected-cleanup-failure");
        int reached = 0;
        _save.BeforeSave = db =>
        {
            if (db.ChangeTracker.Entries<RefreshToken>().Any(x => x.State == EntityState.Deleted))
            {
                Interlocked.Increment(ref reached);
                throw fault;
            }
            return Task.CompletedTask;
        };
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken });
        _save.BeforeSave = null;

        // Assert
        Assert.Equal(1, reached);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var replacement = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(replacement);
        await using (var db = Environment.CreateDbContext())
        {
            Assert.True(await db.RefreshTokens.AsNoTracking().AnyAsync(x => x.Id == staleId));
            Assert.Equal(RevokeReason.Rotated,
                (await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(original.RefreshToken))).RevokeReason);
            var current = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(replacement.RefreshToken));
            Assert.Null(current.RevokedAt);
        }
        var diagnostic = Assert.Single(Environment.Logs.Entries, x => ReferenceEquals(x.Exception, fault)
            && x.Category.EndsWith("AuthService", StringComparison.Ordinal));
        Assert.DoesNotContain(original.RefreshToken, diagnostic.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(replacement.RefreshToken, diagnostic.Message, StringComparison.Ordinal);
        using var bearer = Environment.CreateBearerClient(replacement);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var retry = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = replacement.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        await using var verify = Environment.CreateDbContext();
        Assert.False(await verify.RefreshTokens.AsNoTracking().AnyAsync(x => x.Id == staleId));
        Assert.Equal(2, await verify.RefreshTokens.CountAsync(x => x.UserId == actor.Id && x.RevokeReason == RevokeReason.Rotated));
    }

    [Fact]
    public async Task Refresh_OnLargeExpiredHistory_RemovesAtMostOneHundredRowsPerRotation()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        await SeedExpiredAsync(actor.Id, 105);
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(5, await db.RefreshTokens.CountAsync(x => x.UserId == actor.Id && x.ExpiresAt < DateTime.UtcNow));
        Assert.Equal(RevokeReason.Rotated,
            (await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(original.RefreshToken))).RevokeReason);
    }

    private async Task<Guid> SeedExpiredAsync(string userId, int count)
    {
        await using var db = Environment.CreateDbContext();
        var rows = Enumerable.Range(0, count).Select(_ => new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Token = AccountAccessTests.Hash(Guid.NewGuid().ToString()),
            CreatedAt = DateTime.UtcNow.AddDays(-8),
            ExpiresAt = DateTime.UtcNow.AddDays(-1),
            RevokedAt = DateTime.UtcNow.AddDays(-2),
            RevokeReason = RevokeReason.Rotated
        }).ToList();
        db.RefreshTokens.AddRange(rows);
        await db.SaveChangesAsync();
        return rows[0].Id;
    }
}
