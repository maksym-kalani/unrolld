using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Moderation;

public sealed class HistoryTests : IntegrationTestBase
{
    private readonly QueryProbe _probe = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_probe);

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
            "absent" => "UserId=" + Guid.NewGuid(),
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
                Id = Guid.NewGuid(),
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
            var target = await manager.FindByIdAsync(data.Target.Id);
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
            Id = Guid.Parse($"00000000-0000-0000-0000-{i:D12}"),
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

    private sealed class HistoryData(TestActor target, TestActor staff, List<UserBan> rows)
    {
        public TestActor Target { get; } = target;
        public TestActor Staff { get; } = staff;
        public List<UserBan> Rows { get; } = rows;
    }
}
