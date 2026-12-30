using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Moderation;

public sealed class HistoryTests : IntegrationTestBase
{
    private readonly QueryProbe _probe = new();
    private readonly HistoryClock _clock = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_probe);
        Environment.ConfigureServices = services => services.AddSingleton<TimeProvider>(_clock);
    }

    [Theory]
    [InlineData("target", 2)]
    [InlineData("issuer", 2)]
    [InlineData("active", 2)]
    [InlineData("combined", 1)]
    [InlineData("absent", 0)]
    [InlineData("spaces", 4)]
    public async Task Query_OnHistoryFilters_CombinesExactTargetIssuerAndActiveState(string category, int count)
    {
        // Arrange
        var data = await SeedAsync();
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(data.Staff));
        string query = category switch
        {
            "target" => "UserId=" + data.Target.Id,
            "issuer" => "BannedByUserId=" + data.Staff.Id,
            "active" => "ActiveOnly=true",
            "combined" => $"UserId={data.Target.Id}&BannedByUserId={data.Staff.Id}&ActiveOnly=true",
            "absent" => "UserId=" + 272L,
            _ => "UserId=%20%20&BannedByUserId=%20%20"
        };

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans?" + query);

        // Assert
        Assert.NotNull(page);
        Assert.Equal(count, page.TotalCount);
        Assert.Equal(count, page.Items.Count);
        Assert.Equal(1, page.Page);
        Assert.Equal(20, page.PageSize);
        if (category is "active" or "combined")
            Assert.All(page.Items, item => Assert.True(item.IsActive));
        await using var db = Environment.CreateDbContext();
        Assert.Equal(4, await db.UserBans.AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task Query_OnUserAndBannedByUserIds_FiltersExactStoredParticipants()
    {
        // Arrange
        var data = await SeedAsync();
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(data.Staff));
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.UserBans.Add(new UserBan
            {
                UserId = data.Target.Id,
                BannedByUserId = data.Rows[3].BannedByUserId,
                BannedAt = DateTime.UnixEpoch,
                Reason = "Crossed participants",
            });
            await arrange.SaveChangesAsync();
        }

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>(
            $"/api/bans?UserId={data.Target.Id}&BannedByUserId={data.Staff.Id}");

        // Assert
        Assert.NotNull(page);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(data.Rows.Take(2).Select(row => row.Id).Order(), page.Items.Select(row => row.Id).Order());
    }

    [Theory]
    [InlineData("TargetUserId")]
    [InlineData("IssuerUserId")]
    public async Task Query_OnFormerParticipantKeys_IgnoresThemAsUnknownInputs(string key)
    {
        // Arrange
        var data = await SeedAsync();
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(data.Staff));

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>(
            $"/api/bans?{key}=not-a-participant");

        // Assert
        Assert.NotNull(page);
        Assert.Equal(data.Rows.Count, page.TotalCount);
        Assert.Equal(data.Rows.Select(row => row.Id).Order(), page.Items.Select(row => row.Id).Order());
    }

    [Theory]
    [InlineData("BannedAt", "Asc")]
    [InlineData("bannedat", "Desc")]
    [InlineData("BannedUntil", "Asc")]
    [InlineData("banneduntil", "Desc")]
    [InlineData("", "Asc")]
    [InlineData("  ", "Asc")]
    public async Task Query_OnHistorySorts_UsesPostgresNullOrderUuidTiesAndCompleteDefault(string field, string direction)
    {
        // Arrange
        var data = await SeedAsync();
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(data.Staff));
        bool desc = string.IsNullOrWhiteSpace(field) || direction == "Desc";
        IOrderedEnumerable<UserBan> order;
        if (field.Equals("BannedUntil", StringComparison.OrdinalIgnoreCase))
        {
            order = desc ? data.Rows.OrderByDescending(x => x.BannedUntil is null).ThenByDescending(x => x.BannedUntil)
                : data.Rows.OrderBy(x => x.BannedUntil is null).ThenBy(x => x.BannedUntil);
        }
        else
            order = desc ? data.Rows.OrderByDescending(x => x.BannedAt) : data.Rows.OrderBy(x => x.BannedAt);
        var expected = order.ThenBy(x => x.Id).Select(x => x.Id);
        string query = $"SortBy={Uri.EscapeDataString(field)}&SortDirection={direction}&PageSize=2";

        // Act
        var first = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans?" + query);
        var second = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans?" + query + "&Page=2");
        var empty = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans?" + query + "&Page=3");

        // Assert
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotNull(empty);
        Assert.Equal(expected, first.Items.Concat(second.Items).Select(x => x.Id));
        Assert.Equal(4, empty.TotalCount);
        Assert.Empty(empty.Items);
        Assert.Equal(2, empty.TotalPages);
        Assert.True(empty.HasPreviousPage);
        Assert.False(empty.HasNextPage);
    }

    [Fact]
    public async Task Query_OnChangedParticipantDetails_UsesCurrentEmailWithoutOldSnapshots()
    {
        // Arrange
        var data = await SeedAsync();
        string newEmail = "ж-current-" + Guid.NewGuid().ToString("N") + "@example.test";
        await Environment.WithIdentityAsync(async manager =>
        {
            var target = await manager.FindByIdAsync(data.Target.Id.ToString(CultureInfo.InvariantCulture));
            Assert.NotNull(target);
            Assert.True((await manager.SetEmailAsync(target, newEmail)).Succeeded);
        });
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(data.Staff));

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans?UserId=" + data.Target.Id);

        // Assert
        Assert.NotNull(page);
        Assert.Equal(2, page.Items.Count);
        Assert.All(page.Items, item =>
        {
            Assert.Equal(newEmail, item.UserEmail);
            Assert.Equal(data.Target.Id, item.UserId);
            Assert.Equal(data.Staff.Email, item.BannedByEmail);
        });
        var all = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans");
        Assert.NotNull(all);
        var lifted = all.Items.Single(x => x.UnbannedAt is not null);
        Assert.Equal(data.Staff.Email, lifted.UnbannedByEmail);
    }

    [Fact]
    public async Task Query_OnStaffCreatedBan_ReturnsStoredIdsAndCurrentParticipantDetails()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var issuer = await Environment.CreateActorAsync("Moderator");
        var lifter = await Environment.CreateActorAsync("Admin");
        using var issuerClient = Environment.CreateBearerClient(await Environment.LoginAsync(issuer));
        using var lifterClient = Environment.CreateBearerClient(await Environment.LoginAsync(lifter));
        using var created = await issuerClient.PostAsJsonAsync("/api/bans",
            new BanUserRequest { UserId = target.Id, Reason = "retained synthetic reason" });
        Assert.Equal(HttpStatusCode.NoContent, created.StatusCode);

        // Act
        using var initial = await issuerClient.GetFromJsonAsync<JsonDocument>("/api/bans?UserId=" + target.Id);

        // Assert
        Assert.NotNull(initial);
        var active = Assert.Single(initial.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(target.Id, active.GetProperty("userId").GetInt64());
        Assert.True(active.TryGetProperty("bannedByUserId", out var issuerId));
        Assert.Equal(issuer.Id, issuerId.GetInt64());
        Assert.Equal(target.UserName, active.GetProperty("userName").GetString());
        Assert.Equal(issuer.UserName, active.GetProperty("bannedByUserName").GetString());
        Assert.Equal(JsonValueKind.Null, active.GetProperty("unbannedByUserId").ValueKind);
        Assert.Equal(JsonValueKind.Null, active.GetProperty("unbannedByUserName").ValueKind);
        Assert.Equal(JsonValueKind.Null, active.GetProperty("unbannedByEmail").ValueKind);
        using var lifted = await lifterClient.PostAsJsonAsync("/api/bans/unban",
            new UnbanUserRequest { UserId = target.Id, UnbanReason = "retained synthetic lift" });
        Assert.Equal(HttpStatusCode.NoContent, lifted.StatusCode);
        await Environment.WithIdentityAsync(async manager =>
        {
            foreach (var actor in new[] { target, issuer, lifter })
            {
                var user = await manager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture));
                Assert.NotNull(user);
                Assert.True((await manager.SetUserNameAsync(user, "current_" + actor.UserName)).Succeeded);
                Assert.True((await manager.SetEmailAsync(user, "current_" + actor.Email)).Succeeded);
            }
        });
        using var currentClient = Environment.CreateBearerClient(await Environment.LoginAsync(
            new TestActor(issuer.Id, "current_" + issuer.UserName, "current_" + issuer.Email, issuer.Password)));
        using var current = await currentClient.GetFromJsonAsync<JsonDocument>("/api/bans?UserId=" + target.Id);
        Assert.NotNull(current);
        var item = Assert.Single(current.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(active.GetProperty("id").GetInt64(), item.GetProperty("id").GetInt64());
        Assert.Equal(target.Id, item.GetProperty("userId").GetInt64());
        Assert.Equal(issuer.Id, item.GetProperty("bannedByUserId").GetInt64());
        Assert.Equal(lifter.Id, item.GetProperty("unbannedByUserId").GetInt64());
        Assert.Equal("current_" + target.UserName, item.GetProperty("userName").GetString());
        Assert.Equal("current_" + target.Email, item.GetProperty("userEmail").GetString());
        Assert.Equal("current_" + issuer.UserName, item.GetProperty("bannedByUserName").GetString());
        Assert.Equal("current_" + issuer.Email, item.GetProperty("bannedByEmail").GetString());
        Assert.Equal("current_" + lifter.UserName, item.GetProperty("unbannedByUserName").GetString());
        Assert.Equal("current_" + lifter.Email, item.GetProperty("unbannedByEmail").GetString());
        Assert.Equal("retained synthetic reason", item.GetProperty("reason").GetString());
        Assert.Equal("retained synthetic lift", item.GetProperty("unbanReason").GetString());
        Assert.False(item.GetProperty("isActive").GetBoolean());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(7)]
    public async Task Query_OnDeletedParticipants_RetainsFilteredIdsAndRedactsEachEmail(int deletedParticipants)
    {
        // Arrange
        var actors = new[]
        {
            await Environment.CreateActorAsync("Admin"),
            await Environment.CreateActorAsync("Moderator"),
            await Environment.CreateActorAsync("Admin")
        };
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var ban = new UserBan
        {
            UserId = actors[0].Id,
            BannedByUserId = actors[1].Id,
            UnbannedByUserId = actors[2].Id,
            BannedAt = DateTime.UnixEpoch,
            UnbannedAt = DateTime.UnixEpoch.AddDays(1),
            Reason = "retained synthetic text@example.test",
            UnbanReason = "retained lift text"
        };
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.UserBans.Add(ban);
            arrange.UserBans.Add(new UserBan { UserId = actors[0].Id, Reason = "absent actors" });
            for (int i = 0; i < actors.Length; i++)
            {
                if ((deletedParticipants & (1 << i)) == 0)
                    continue;
                var user = await arrange.Users.SingleAsync(user => user.Id == actors[i].Id);
                user.DeletedAt = DateTime.UnixEpoch;
                user.UserName = $"deleted-user-aaaaaaa{i}";
            }
            await arrange.SaveChangesAsync();
        }

        // Act
        using var result = await client.GetFromJsonAsync<JsonDocument>(
            $"/api/bans?UserId={actors[0].Id}&BannedByUserId={actors[1].Id}&PageSize=1");

        // Assert
        Assert.NotNull(result);
        Assert.Equal(1, result.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, result.RootElement.GetProperty("pageSize").GetInt32());
        var item = Assert.Single(result.RootElement.GetProperty("items").EnumerateArray());
        string[] emails = ["userEmail", "bannedByEmail", "unbannedByEmail"];
        for (int i = 0; i < actors.Length; i++)
        {
            var hiddenEmail = i == 0 ? string.Empty : null;
            var expectedEmail = (deletedParticipants & (1 << i)) == 0 ? actors[i].Email : hiddenEmail;
            Assert.Equal(expectedEmail, item.GetProperty(emails[i]).GetString());
        }
        string[] names = ["userName", "bannedByUserName", "unbannedByUserName"];
        string[] ids = ["userId", "bannedByUserId", "unbannedByUserId"];
        for (int i = 0; i < actors.Length; i++)
        {
            bool deleted = (deletedParticipants & (1 << i)) != 0;
            Assert.True(item.TryGetProperty(ids[i], out var participantId));
            Assert.Equal(actors[i].Id, participantId.GetInt64());
            Assert.Equal(deleted ? $"deleted-user-aaaaaaa{i}" : actors[i].UserName,
                item.GetProperty(names[i]).GetString());
        }
        Assert.Equal(ban.Id, item.GetProperty("id").GetInt64());
        Assert.Equal(ban.Reason, item.GetProperty("reason").GetString());
        Assert.Equal(ban.UnbanReason, item.GetProperty("unbanReason").GetString());
        Assert.Equal(ban.BannedAt, item.GetProperty("bannedAt").GetDateTime());
        Assert.Equal(ban.UnbannedAt, item.GetProperty("unbannedAt").GetDateTime());
        await using var db = Environment.CreateDbContext();
        var stored = await db.UserBans.AsNoTracking().SingleAsync(row => row.Id == ban.Id);
        Assert.Equal((ban.UserId, ban.BannedByUserId, ban.UnbannedByUserId),
            (stored.UserId, stored.BannedByUserId, stored.UnbannedByUserId));
        Assert.Equal(2, await db.UserBans.CountAsync());
    }

    [Fact]
    public async Task Query_OnExpiryDuringItemRead_UsesOneEvaluationTimeAndStrictEnd()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var end = new DateTime(2025, 1, 1, 0, 0, 1, DateTimeKind.Utc);
        _clock.Now = new DateTimeOffset(end.AddSeconds(-1));
        var ban = new UserBan { UserId = target.Id, BannedAt = end.AddDays(-1), BannedUntil = end, Reason = "boundary" };
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.UserBans.Add(ban);
            await arrange.SaveChangesAsync();
        }
        _probe.BeforeRead = sql =>
        {
            if (sql.Contains("\"UserBans\"", StringComparison.Ordinal) && sql.Contains("LIMIT", StringComparison.Ordinal))
                _clock.Now = new DateTimeOffset(end);
            return Task.CompletedTask;
        };

        // Act
        var crossing = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>(
            $"/api/bans?UserId={target.Id}&ActiveOnly=true");
        var atEnd = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>(
            $"/api/bans?UserId={target.Id}&ActiveOnly=true");
        var history = await client.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans?UserId=" + target.Id);

        // Assert
        Assert.NotNull(crossing);
        Assert.Equal(1, crossing.TotalCount);
        Assert.True(Assert.Single(crossing.Items).IsActive);
        Assert.NotNull(atEnd);
        Assert.Equal(0, atEnd.TotalCount);
        Assert.Empty(atEnd.Items);
        Assert.NotNull(history);
        Assert.False(Assert.Single(history.Items).IsActive);
        await using var db = Environment.CreateDbContext();
        var stored = await db.UserBans.AsNoTracking().SingleAsync(row => row.Id == ban.Id);
        Assert.Equal(end, stored.BannedUntil);
        Assert.Null(stored.UnbannedAt);
        Assert.Null(stored.UnbannedByUserId);
        Assert.Null(stored.UnbanReason);
    }

    [Fact]
    public async Task Query_OnInterleavedBanWrite_ReturnsEarlierCountAndLaterItems()
    {
        // Arrange
        var data = await SeedAsync();
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(data.Staff));
        var gate = new AsyncGate();
        int armed = 1;
        _probe.BeforeRead = sql => sql.Contains("\"UserBans\"", StringComparison.Ordinal) && sql.Contains("LIMIT", StringComparison.Ordinal)
            && !sql.Contains("count(*)", StringComparison.Ordinal) && Interlocked.Exchange(ref armed, 0) == 1
                ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var request = client.GetFromJsonAsync<PagedResponse<UserBanResponse>>("/api/bans");
        try
        {
            await gate.Arrived;
            Assert.False(request.IsCompleted);
            using var ban = await client.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = data.Target.Id, Reason = "interleaved" });
            Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        var page = await request;

        // Assert
        Assert.NotNull(page);
        Assert.Equal(4, page.TotalCount);
        Assert.Equal(5, page.Items.Count);
        Assert.Contains(page.Items, x => x.Reason == "interleaved");
        await using var db = Environment.CreateDbContext();
        Assert.Equal(5, await db.UserBans.AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task Unban_OnMaximumReason_PersistsExactTextAndNoActiveBanRejectsUnchanged()
    {
        // Arrange
        var data = await SeedAsync();
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(data.Staff));
        string reason = new('x', 500);

        // Act
        using var first = await client.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = data.Target.Id, UnbanReason = reason });
        using var second = await client.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = data.Target.Id });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        await HttpAssert.ProblemAsync(second, HttpStatusCode.BadRequest);
        await using var db = Environment.CreateDbContext();
        var lifted = await db.UserBans.AsNoTracking().SingleAsync(x => x.Id == data.Rows[0].Id);
        Assert.Equal(reason, lifted.UnbanReason);
        Assert.Equal(data.Staff.Id, lifted.UnbannedByUserId);
        Assert.NotNull(lifted.UnbannedAt);
        Assert.Equal(4, await db.UserBans.CountAsync());
    }

    private async Task<HistoryData> SeedAsync()
    {
        var target = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        var staff = await Environment.CreateActorAsync("Moderator");
        var otherStaff = await Environment.CreateActorAsync("Admin");
        var time = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var future = DateTime.UtcNow.AddDays(10);
        var rows = Enumerable.Range(1, 4).Select(i => new UserBan
        {

            UserId = i <= 2 ? target.Id : other.Id,
            BannedByUserId = i <= 2 ? staff.Id : otherStaff.Id,
            BannedAt = time.AddDays(i % 2),
            Reason = "retained " + i,
            BannedUntil = i switch { 1 => null, 2 => time.AddDays(2), _ => future },
            UnbannedAt = i == 3 ? time.AddDays(3) : null,
            UnbannedByUserId = i == 3 ? staff.Id : null
        }).ToList();
        await using var db = Environment.CreateDbContext();
        db.UserBans.AddRange(rows);
        await db.SaveChangesAsync();
        return new HistoryData(target, staff, await db.UserBans.AsNoTracking().OrderBy(x => x.Id).ToListAsync());
    }

    private sealed class HistoryClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class HistoryData(TestActor target, TestActor staff, List<UserBan> rows)
    {
        public TestActor Target { get; } = target;
        public TestActor Staff { get; } = staff;
        public List<UserBan> Rows { get; } = rows;
    }
}
