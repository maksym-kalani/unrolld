using System.Data.Common;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class ExpiryBoundaryTests : IntegrationTestBase
{
    private readonly QueryProbe _probe = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_probe);

    [Theory]
    [InlineData("users", -1)]
    [InlineData("users", 0)]
    [InlineData("users", 30000)]
    [InlineData("bans", -1)]
    [InlineData("bans", 0)]
    [InlineData("bans", 30000)]
    public async Task Query_OnEndAlignedToRealQueryEvaluation_UsesStrictProviderExpiryBoundary(string route, int offsetMilliseconds)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var id = Guid.NewGuid();
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.UserBans.Add(new UserBan { Id = id, UserId = target.Id, BannedAt = DateTime.UtcNow.AddDays(-1), Reason = "boundary" });
            await arrange.SaveChangesAsync();
        }
        int armed = 1;
        DateTime? persistedEnd = null;
        _probe.BeforeCommand = async command =>
        {
            if (!command.CommandText.Contains("count(*)", StringComparison.Ordinal)
                || !command.CommandText.Contains("\"UserBans\"", StringComparison.Ordinal)
                || Interlocked.Exchange(ref armed, 0) != 1)
                return;
            var evaluation = command.Parameters.Cast<DbParameter>().Select(parameter => parameter.Value).OfType<DateTime>().Single();
            await using var arrange = Environment.CreateDbContext();
            var row = await arrange.UserBans.SingleAsync(x => x.Id == id);
            row.BannedUntil = evaluation.AddMilliseconds(offsetMilliseconds);
            await arrange.SaveChangesAsync();
            persistedEnd = (await arrange.UserBans.AsNoTracking().SingleAsync(x => x.Id == id)).BannedUntil;
        };

        // Act
        int count;
        if (route == "users")
        {
            var page = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?Search={target.UserName}&IsBanned=true");
            Assert.NotNull(page);
            Assert.All(page.Items, item => Assert.True(item.IsBanned));
            count = page.TotalCount;
        }
        else
        {
            var page = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>($"/api/bans?TargetUserId={target.Id}&ActiveOnly=true");
            Assert.NotNull(page);
            count = page.TotalCount;
        }

        // Assert
        Assert.Equal(0, armed);
        Assert.NotNull(persistedEnd);
        Assert.Equal(offsetMilliseconds > 0 ? 1 : 0, count);
        await using var db = Environment.CreateDbContext();
        var stored = await db.UserBans.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(persistedEnd, stored.BannedUntil);
        Assert.Null(stored.UnbannedAt);
        Assert.Null(stored.UnbannedByUserId);
        Assert.Null(stored.UnbanReason);
    }
}
