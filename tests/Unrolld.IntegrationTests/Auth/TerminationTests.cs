using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class TerminationTests : IntegrationTestBase
{
    [Fact]
    public async Task Revoke_OnBodylessAuthenticatedRequest_TerminatesAllDevicesForOnlyTheActor()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var control = await Environment.CreateActorAsync("User");
        var first = await ProvePairAsync(await Environment.LoginAsync(actor));
        var second = await ProvePairAsync(await Environment.LoginAsync(actor));
        var unaffected = await ProvePairAsync(await Environment.LoginAsync(control));
        await using var baseline = Environment.CreateDbContext();
        var stamp = (await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp;
        using var client = Environment.CreateBearerClient(first);

        // Act
        using var response = await client.PostAsync("/api/auth/revoke", null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertPairAsync(first, HttpStatusCode.Unauthorized);
        await AssertPairAsync(second, HttpStatusCode.Unauthorized);
        await AssertPairAsync(unaffected, HttpStatusCode.OK);
        await using var db = Environment.CreateDbContext();
        Assert.False(stamp == (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp);
        Assert.All(await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync(),
            token => Assert.NotNull(token.RevokedAt));
        Assert.Equal(2, await db.RefreshTokens.CountAsync(x => x.UserId == actor.Id
            && x.RevokeReason == Unrolld.Data.Entities.RevokeReason.Rotated));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refresh_OnRetainedRotatedReplay_TerminatesOnlyBeforeOriginalExpiry(bool unexpired)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var control = await Environment.CreateActorAsync("User");
        var first = await ProvePairAsync(await Environment.LoginAsync(actor));
        var replaySecret = first.RefreshToken;
        first = await ProvePairAsync(first);
        var second = await ProvePairAsync(await Environment.LoginAsync(actor));
        var unaffected = await Environment.LoginAsync(control);
        await using (var arrange = Environment.CreateDbContext())
        {
            var history = await arrange.RefreshTokens.SingleAsync(x => x.Token == AccountAccessTests.Hash(replaySecret));
            history.ExpiresAt = DateTime.UtcNow.AddDays(unexpired ? 1 : -1);
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var stamp = (await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp;
        using var client = Environment.CreateClient();

        // Act
        using var replay = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = replaySecret });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        await using var db = Environment.CreateDbContext();
        var current = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.Equal(unexpired, stamp != current.SecurityStamp);
        Assert.Equal(Unrolld.Data.Entities.RevokeReason.Rotated,
            (await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(replaySecret))).RevokeReason);
        var expected = unexpired ? HttpStatusCode.Unauthorized : HttpStatusCode.OK;
        using var firstBearer = Environment.CreateBearerClient(first);
        using var firstRead = await firstBearer.GetAsync("/api/game-systems");
        Assert.Equal(expected, firstRead.StatusCode);
        using var secondBearer = Environment.CreateBearerClient(second);
        using var secondRead = await secondBearer.GetAsync("/api/game-systems");
        Assert.Equal(expected, secondRead.StatusCode);
        using var otherBearer = Environment.CreateBearerClient(unaffected);
        using var otherRead = await otherBearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, otherRead.StatusCode);
        foreach (var pair in new[] { first, second })
        {
            using var refresh = await client.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = pair.RefreshToken });
            Assert.Equal(expected, refresh.StatusCode);
        }
        using var controlRefresh = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = unaffected.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, controlRefresh.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public async Task Refresh_OnOldestOrNewestOfFiveCredentials_RetainsHistoryAndReplayTerminatesOnlyTheActor(int index)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var control = await Environment.CreateActorAsync("User");
        var devices = new List<AuthResponse>();
        for (int i = 0; i < 5; i++)
            devices.Add(await Environment.LoginAsync(actor));
        var unaffected = await Environment.LoginAsync(control);
        await using (var arrange = Environment.CreateDbContext())
        {
            for (int i = 0; i < devices.Count; i++)
            {
                var hash = AccountAccessTests.Hash(devices[i].RefreshToken);
                var token = await arrange.RefreshTokens.SingleAsync(x => x.Token == hash);
                token.CreatedAt = DateTime.UtcNow.Date.AddDays(i - devices.Count);
            }
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
        Assert.Equal(5, before.Count);
        Assert.All(before, token => Assert.True(token.IsActive));
        var stamp = (await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp;
        var controlStamp = (await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == control.Id)).SecurityStamp;
        var original = devices[index];
        var originalRow = before.Single(x => x.Token == AccountAccessTests.Hash(original.RefreshToken));
        using var client = Environment.CreateClient();

        // Act
        using var rotation = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken });

        // Assert
        Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
        var replacement = await rotation.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(replacement);
        await using (var db = Environment.CreateDbContext())
        {
            var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
            Assert.Equal(6, tokens.Count);
            var history = Assert.Single(tokens, x => x.Id == originalRow.Id);
            Assert.Equal(Unrolld.Data.Entities.RevokeReason.Rotated, history.RevokeReason);
            Assert.NotNull(history.RevokedAt);
            Assert.Equal(originalRow.ExpiresAt, history.ExpiresAt);
            Assert.True(history.ExpiresAt > DateTime.UtcNow);
            Assert.Equal(5, tokens.Count(x => x.IsActive));
            foreach (var other in before.Where(x => x.Id != originalRow.Id))
            {
                var current = Assert.Single(tokens, x => x.Id == other.Id);
                Assert.Null(current.RevokedAt);
                Assert.Null(current.RevokeReason);
                Assert.Equal(other.ExpiresAt, current.ExpiresAt);
            }
            Assert.True(stamp == (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp);
        }
        devices.Add(replacement);
        foreach (var device in devices)
        {
            using var bearer = Environment.CreateBearerClient(device);
            using var read = await bearer.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        }
        using var replayClient = CreateBoundClient(client.BaseAddress!);
        using var replay = await replayClient.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken });
        await HttpAssert.ProblemAsync(replay, HttpStatusCode.Unauthorized);
        await using (var db = Environment.CreateDbContext())
        {
            Assert.False(stamp == (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp);
            var tokens = await db.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id).ToListAsync();
            Assert.Equal(6, tokens.Count);
            Assert.All(tokens, token => Assert.NotNull(token.RevokedAt));
            var history = Assert.Single(tokens, x => x.Id == originalRow.Id);
            Assert.Equal(Unrolld.Data.Entities.RevokeReason.Rotated, history.RevokeReason);
            Assert.Equal(originalRow.ExpiresAt, history.ExpiresAt);
            Assert.True(controlStamp == (await db.Users.AsNoTracking().SingleAsync(x => x.Id == control.Id)).SecurityStamp);
            Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.UserId == control.Id)).RevokedAt);
        }
        foreach (var device in devices)
        {
            using var bearer = Environment.CreateBearerClient(device);
            using var read = await bearer.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
            using var refresh = await replayClient.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = device.RefreshToken });
            await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        }
        await AssertPairAsync(unaffected, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_OnExplicitNonRotatedRevocation_PreservesLaterCredentialsAndStamp()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var revoked = await Environment.LoginAsync(actor);
        var later = await ProvePairAsync(await Environment.LoginAsync(actor));
        await using (var arrange = Environment.CreateDbContext())
        {
            var token = await arrange.RefreshTokens.SingleAsync(x => x.Token == AccountAccessTests.Hash(revoked.RefreshToken));
            token.RevokedAt = DateTime.UtcNow;
            token.RevokeReason = Unrolld.Data.Entities.RevokeReason.UserRevoked;
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var stamp = (await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp;
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = revoked.RefreshToken });

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.True(stamp == (await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id)).SecurityStamp);
        Assert.Equal(Unrolld.Data.Entities.RevokeReason.UserRevoked,
            (await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(revoked.RefreshToken))).RevokeReason);
        await AssertPairAsync(later, HttpStatusCode.OK);
    }

    private static HttpClient CreateBoundClient(Uri baseAddress)
    {
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (context, ct) =>
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    socket.Bind(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
                    await socket.ConnectAsync(context.DnsEndPoint, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
        return new HttpClient(handler) { BaseAddress = baseAddress, Timeout = TimeSpan.FromSeconds(30) };
    }

    private async Task<AuthResponse> ProvePairAsync(AuthResponse auth)
    {
        using var bearer = Environment.CreateBearerClient(auth);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var client = Environment.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var replacement = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(replacement);
        using var replacementBearer = Environment.CreateBearerClient(replacement);
        using var replacementRead = await replacementBearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, replacementRead.StatusCode);
        return replacement;
    }

    private async Task AssertPairAsync(AuthResponse auth, HttpStatusCode expected)
    {
        using var bearer = Environment.CreateBearerClient(auth);
        using var read = await bearer.GetAsync("/api/game-systems");
        Assert.Equal(expected, read.StatusCode);
        using var client = Environment.CreateClient();
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(expected, refresh.StatusCode);
    }
}
