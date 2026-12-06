using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class ReplayBoundaryTests : IntegrationTestBase
{
    private static readonly DateTime EvaluationTime = DateTime.UtcNow.Date.AddDays(1);

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.ConfigureServices = services =>
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(EvaluationTime));

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Refresh_OnOriginalExpiryBoundary_TerminatesOnlyStrictlyBeforeExpiry(int elapsedSeconds)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var original = await Environment.LoginAsync(actor);
        var later = await Environment.LoginAsync(actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var row = await arrange.RefreshTokens.SingleAsync(x => x.Token == AccountAccessTests.Hash(original.RefreshToken));
            row.RevokedAt = DateTime.UtcNow;
            row.RevokeReason = RevokeReason.Rotated;
            row.ExpiresAt = EvaluationTime.AddSeconds(-elapsedSeconds);
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var stamp = (await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp;
        using var client = Environment.CreateClient();

        // Act
        using var replay = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(elapsedSeconds < 0, stamp != (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp);
        var current = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(later.RefreshToken));
        Assert.Equal(elapsedSeconds < 0, current.RevokedAt is not null);
        var history = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(original.RefreshToken));
        Assert.Equal(EvaluationTime.AddSeconds(-elapsedSeconds), history.ExpiresAt);
        Assert.Equal(RevokeReason.Rotated, history.RevokeReason);
        using var bearer = Environment.CreateBearerClient(later);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(elapsedSeconds < 0 ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, read.StatusCode);
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = later.RefreshToken });
        Assert.Equal(elapsedSeconds < 0 ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, refresh.StatusCode);
    }
}
