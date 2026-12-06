using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class PasswordSessionTests : IntegrationTestBase
{
    [Theory]
    [InlineData("reset")]
    [InlineData("change")]
    public async Task PasswordOperation_OnSuccess_EndsEveryProvenDevicePairAndRequiresFreshLogin(string operation)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var pairs = new[] { await Environment.LoginAsync(actor), await Environment.LoginAsync(actor) };
        var unaffected = await Environment.CreateActorAsync("User");
        var other = await Environment.LoginAsync(unaffected);
        using var anonymous = Environment.CreateClient();
        for (int i = 0; i < pairs.Length; i++)
        {
            using var bearer = Environment.CreateBearerClient(pairs[i]);
            using var read = await bearer.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = pairs[i].RefreshToken });
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
            pairs[i] = (await refresh.Content.ReadFromJsonAsync<AuthResponse>())!;
            Assert.NotNull(pairs[i]);
            using var replacementBearer = Environment.CreateBearerClient(pairs[i]);
            using var replacementRead = await replacementBearer.GetAsync("/api/game-systems");
            Assert.Equal(HttpStatusCode.OK, replacementRead.StatusCode);
        }
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        var active = await baseline.RefreshTokens.AsNoTracking().Where(x => x.UserId == actor.Id && x.RevokedAt == null).ToListAsync();
        Assert.Equal(2, active.Count);
        Assert.True(active.Select(x => x.Token).ToHashSet().SetEquals(pairs.Select(x => AccountAccessTests.Hash(x.RefreshToken))));
        using var caller = Environment.CreateBearerClient(pairs[0]);
        string replacement = AccountAccessTests.Password("minimum");

        // Act
        using var response = operation == "reset"
            ? await anonymous.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = actor.Email.ToUpperInvariant(),
                Token = proof,
                NewPassword = replacement
            })
            : await caller.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
            {
                CurrentPassword = actor.Password,
                NewPassword = replacement
            });

        // Assert
        Assert.Equal(operation == "reset" ? HttpStatusCode.OK : HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await using (var db = Environment.CreateDbContext())
        {
            var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
            Assert.True(before.PasswordHash != after.PasswordHash);
            Assert.True(before.SecurityStamp != after.SecurityStamp);
            Assert.False(after.EmailConfirmed);
            foreach (var credential in active)
            {
                var token = await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Id == credential.Id);
                Assert.NotNull(token.RevokedAt);
                Assert.Equal(RevokeReason.SecurityRevocation, token.RevokeReason);
            }
        }
        foreach (var pair in pairs)
        {
            using var bearer = Environment.CreateBearerClient(pair);
            using var read = await bearer.GetAsync("/api/game-systems");
            await HttpAssert.ProblemAsync(read, HttpStatusCode.Unauthorized);
            using var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = pair.RefreshToken });
            await HttpAssert.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        }
        using var otherBearer = Environment.CreateBearerClient(other);
        using var otherRead = await otherBearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, otherRead.StatusCode);
        using var otherRefresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest { RefreshToken = other.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, otherRefresh.StatusCode);
        var fresh = await Environment.LoginAsync(new TestActor(actor.Id, actor.UserName, actor.Email, replacement));
        using var freshBearer = Environment.CreateBearerClient(fresh);
        using var freshRead = await freshBearer.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, freshRead.StatusCode);
    }
}
