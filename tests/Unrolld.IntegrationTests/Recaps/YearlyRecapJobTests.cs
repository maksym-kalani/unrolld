using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NodaTime;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Recaps;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Recaps;

public sealed class YearlyRecapJobTests : IntegrationTestBase
{
    private const string Recaps = "/api/recaps";
    private static readonly DateOnly FirstStart = new(2026, 12, 1);
    private static readonly DateOnly FirstEnd = new(2027, 12, 3);
    private static readonly DateTimeOffset FirstDue = new(2027, 12, 3, 5, 0, 0, TimeSpan.Zero);
    private readonly ScheduledJobClock _clock = new(new DateTimeOffset(2026, 12, 30, 4, 59, 0, TimeSpan.Zero));
    private readonly SaveProbe _saves = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_saves);
        Environment.ConfigureServices = services =>
        {
            services.AddSingleton<TimeProvider>(_clock);
            services.AddSingleton(DateTimeZoneProviders.Tzdb["America/New_York"]);
            foreach (var job in services.Where(service => service.ServiceType == typeof(IHostedService)
                && service.ImplementationType?.Name != "YearlyRecapJob").ToArray())
                services.Remove(job);
        };
    }

    [Fact]
    public async Task Generation_OnFirstIssue_PublishesPrivateSnapshotsWithExistingRecordsAndHistoricalCredit()
    {
        var delay = await ReadDelayAsync();
        var owner = await Environment.CreateActorAsync("User");
        var peer = await Environment.CreateActorAsync("Admin");
        var idle = await Environment.CreateActorAsync("User");
        var late = await Environment.CreateActorAsync("User");
        var (gameId, campaignId) = await AddRecordedPlayAsync(owner.Id, peer.Id, late.Id);
        using var ownerClient = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        using var peerClient = Environment.CreateBearerClient(await Environment.LoginAsync(peer));
        using var idleClient = Environment.CreateBearerClient(await Environment.LoginAsync(idle));
        using var lateClient = Environment.CreateBearerClient(await Environment.LoginAsync(late));
        using var anonymous = Environment.CreateClient();

        Assert.Empty((await ReadAsync(ownerClient)).Items);
        _clock.Advance(FirstDue.AddMinutes(-1) - _clock.GetUtcNow());
        delay.Fire();
        delay = await ReadDelayAsync();
        Assert.Empty((await ReadAsync(ownerClient)).Items);

        _clock.Advance(TimeSpan.FromDays(1));
        delay.Fire();
        await ReadDelayAsync();
        using var response = await ownerClient.GetAsync($"{Recaps}?year=2027");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var page = Assert.IsType<PagedResponse<UserRecapResponse>>(await response.Content.ReadFromJsonAsync<PagedResponse<UserRecapResponse>>());
        var recap = Assert.Single(page.Items);
        Assert.Equal(1, page.Page);
        Assert.Equal(20, page.PageSize);
        Assert.Equal(2027, recap.Year);
        Assert.Equal(FirstStart, recap.PeriodStartDate);
        Assert.Equal(FirstEnd, recap.PeriodEndDateExclusive);

        var metrics = recap.Metrics;
        Assert.Equal(4, metrics.PlayActivity.SessionCount);
        Assert.Equal(1, metrics.PlayActivity.GameCount);
        Assert.Equal(2, metrics.PlayActivity.CampaignCount);
        Assert.Equal(gameId, Assert.Single(metrics.PlayActivity.TopGames).GameId);
        Assert.Equal(campaignId, metrics.PlayActivity.TopCampaigns[0].CampaignId);
        Assert.Equal(["cooperative", "fantasy"], metrics.PlayActivity.TopTags.Select(tag => tag.Tag));
        Assert.All(metrics.PlayActivity.TopTags, tag =>
        {
            Assert.Equal(1, tag.Count);
            Assert.Equal(1, tag.Position);
        });
        Assert.Equal(1, metrics.SessionRoles.MasterSessionCount);
        Assert.Equal(3, metrics.SessionRoles.PlayerSessionCount);
        var master = Assert.Single(metrics.SessionRoles.TopMasters);
        Assert.Equal(peer.Id, master.UserId);
        Assert.Equal(2, master.Count);
        Assert.Equal(1, metrics.SharedPlay.CoPlayerCount);
        Assert.Equal(2, Assert.Single(metrics.SharedPlay.TopCoPlayers).Count);
        Assert.Equal(13, metrics.CalendarActivity.MonthlySessions.Count);
        Assert.Equal((2026, 12, 2L), (metrics.CalendarActivity.MonthlySessions[0].Year,
            metrics.CalendarActivity.MonthlySessions[0].Month, metrics.CalendarActivity.MonthlySessions[0].SessionCount));
        Assert.Equal((2027, 12, 1L), (metrics.CalendarActivity.MonthlySessions[^1].Year,
            metrics.CalendarActivity.MonthlySessions[^1].Month, metrics.CalendarActivity.MonthlySessions[^1].SessionCount));
        Assert.Equal(2026, Assert.Single(metrics.CalendarActivity.MostActiveMonths).Year);
        Assert.Equal(3, metrics.CalendarActivity.ActiveMonthCount);
        Assert.Equal(2, metrics.CalendarActivity.LongestWeekStreak);
        Assert.Equal(28m / (FirstEnd.DayNumber - FirstStart.DayNumber), metrics.CalendarActivity.AverageSessionsPerWeek);
        Assert.Equal(1, metrics.CatalogInterests.FavoriteAdditionCount);
        Assert.Equal(0, metrics.CatalogInterests.WishlistAdditionCount);
        Assert.Equal(1, metrics.Reviews.ReviewCount);

        var peerRecap = Assert.Single((await ReadAsync(peerClient)).Items);
        Assert.NotEqual(recap.Id, peerRecap.Id);
        var idleMetrics = Assert.Single((await ReadAsync(idleClient)).Items).Metrics;
        Assert.Equal(0, idleMetrics.PlayActivity.SessionCount);
        Assert.Empty(idleMetrics.CalendarActivity.MostActiveMonths);
        Assert.Empty((await ReadAsync(lateClient)).Items);
        Assert.Empty((await ReadAsync(ownerClient, $"{Recaps}?year=2026")).Items);
        using var invalid = await ownerClient.GetAsync($"{Recaps}?year=0");
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        using var unauthenticated = await anonymous.GetAsync(Recaps);
        await HttpAssert.ProblemAsync(unauthenticated, HttpStatusCode.Unauthorized);
        await AssertNotificationAsync(ownerClient, recap.Id);

        await using var db = Environment.CreateDbContext();
        await db.CampaignSessions.Where(session => session.CampaignId == campaignId).ExecuteDeleteAsync();
        Assert.Equal(4, Assert.Single((await ReadAsync(ownerClient)).Items).Metrics.PlayActivity.SessionCount);
        using var deletion = await peerClient.DeleteAsync($"/api/users/{owner.Id}");
        deletion.EnsureSuccessStatusCode();
        Assert.False(await db.UserRecaps.AnyAsync(saved => saved.UserId == owner.Id));
        Assert.False(await db.Notifications.AnyAsync(notification => notification.RecipientId == owner.Id));
        var peerAfterDeletion = Assert.Single((await ReadAsync(peerClient)).Items);
        Assert.Equal(peerRecap.Metrics.SharedPlay.CoPlayerCount, peerAfterDeletion.Metrics.SharedPlay.CoPlayerCount);
    }

    [Fact]
    public async Task Generation_OnNotificationSaveFailure_RollsBackAndCatchesUpWithoutDuplicates()
    {
        var delay = await ReadDelayAsync();
        var owner = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        _saves.BeforeSave = db => db.ChangeTracker.Entries<Notification>().Any(entry => entry.State == EntityState.Added
            && entry.Entity.Kind == NotificationKind.YearlyRecapReady)
            ? throw new InvalidOperationException("Injected recap notification save failure.") : Task.CompletedTask;

        _clock.Advance(FirstDue - _clock.GetUtcNow());
        delay.Fire();
        delay = await ReadDelayAsync();
        Assert.Empty((await ReadAsync(client)).Items);
        await using var persisted = Environment.CreateDbContext();
        Assert.False(await persisted.Notifications.AnyAsync(notification => notification.RecipientId == owner.Id));
        Assert.Equal(2027, (await persisted.YearlyRecapProgress.AsNoTracking().SingleAsync()).NextIssueYear);

        _saves.BeforeSave = null;
        _clock.Advance(TimeSpan.FromDays(366));
        delay.Fire();
        delay = await ReadDelayAsync();
        var firstPage = await ReadAsync(client, $"{Recaps}?pageSize=1");
        var latest = Assert.Single(firstPage.Items);
        Assert.Equal(2, firstPage.TotalCount);
        Assert.Equal(2028, latest.Year);
        Assert.Equal(FirstEnd, latest.PeriodStartDate);
        Assert.Equal(new DateOnly(2028, 12, 1), latest.PeriodEndDateExclusive);
        var first = Assert.Single((await ReadAsync(client, $"{Recaps}?pageSize=1&page=2")).Items);
        Assert.Equal(2027, first.Year);
        Assert.Equal(FirstStart, first.PeriodStartDate);
        Assert.Equal(FirstEnd, first.PeriodEndDateExclusive);
        Assert.Equal(2029, (await persisted.YearlyRecapProgress.AsNoTracking().SingleAsync()).NextIssueYear);

        _clock.Advance(TimeSpan.FromDays(1));
        delay.Fire();
        await ReadDelayAsync();
        Assert.Equal([latest.Id, first.Id], (await ReadAsync(client)).Items.Select(recap => recap.Id));
        Assert.Equal(2, await persisted.Notifications.CountAsync(notification => notification.RecipientId == owner.Id
            && notification.Kind == NotificationKind.YearlyRecapReady));
    }

    private async Task<ScheduledJobClock.ScheduledTimer> ReadDelayAsync()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), (await _clock.NextTimerAsync()).DueTime);
        var delay = await _clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromDays(1), delay.DueTime);
        return delay;
    }

    private async Task<(long GameId, long CampaignId)> AddRecordedPlayAsync(long owner, long peer, long late)
    {
        await using var db = Environment.CreateDbContext();
        var startedAt = new DateTime(2026, 12, 1, 5, 0, 0, DateTimeKind.Utc);
        var game = new Game { Name = "Played game", CreatedAt = startedAt };
        var otherGame = new Game { Name = "Other game", CreatedAt = startedAt };
        db.Games.AddRange(game, otherGame);
        (await db.Users.SingleAsync(user => user.Id == late)).CreatedAt = FirstDue.UtcDateTime;
        await db.SaveChangesAsync();
        db.GameTags.AddRange(new GameTag { GameId = game.Id, Value = "cooperative" },
            new GameTag { GameId = game.Id, Value = "fantasy" });
        db.UserFavoriteGames.Add(new UserFavoriteGame { UserId = owner, GameId = game.Id, AddedAt = startedAt });
        db.UserWishlistGames.Add(new UserWishlistGame { UserId = owner, GameId = game.Id, AddedAt = FirstDue.UtcDateTime });
        db.Reviews.AddRange(new Review { AuthorId = owner, GameId = game.Id, Rating = 5, Text = "Edited", CreatedAt = startedAt },
            new Review { AuthorId = owner, GameId = otherGame.Id, Rating = 4, Text = "Earlier", CreatedAt = startedAt.AddSeconds(-1) });
        var recurring = new Campaign
        {
            Name = "Recurring",
            CreatorUserId = peer,
            GameId = game.Id,
            CreatedAt = startedAt,
            Status = CampaignStatus.Ongoing
        };
        var oneshot = new Campaign
        {
            Name = "Oneshot",
            CreatorUserId = owner,
            GameId = game.Id,
            CreatedAt = startedAt,
            IsOneshot = true,
            Status = CampaignStatus.Ongoing
        };
        db.Campaigns.AddRange(recurring, oneshot);
        await db.SaveChangesAsync();
        AddParticipation(db, recurring.Id, peer, startedAt);
        AddParticipation(db, recurring.Id, owner, startedAt);
        AddParticipation(db, oneshot.Id, owner, startedAt);
        db.CampaignMasterAssignments.AddRange(Master(recurring.Id, peer, startedAt), Master(oneshot.Id, owner, startedAt));
        var absentPeer = new CampaignSession { CampaignId = recurring.Id, Date = new DateOnly(2027, 12, 2) };
        db.CampaignSessions.AddRange(
            new CampaignSession { CampaignId = recurring.Id, Date = FirstStart },
            new CampaignSession { CampaignId = recurring.Id, Date = new DateOnly(2026, 12, 30) },
            new CampaignSession { CampaignId = oneshot.Id, Date = new DateOnly(2027, 1, 6) },
            absentPeer,
            new CampaignSession { CampaignId = recurring.Id, Date = FirstEnd },
            new CampaignSession { CampaignId = recurring.Id, Date = FirstStart.AddDays(-1) },
            new CampaignSession { CampaignId = recurring.Id, Date = FirstStart.AddDays(1), IsNotHeld = true });
        await db.SaveChangesAsync();
        var peerParticipant = await db.CampaignParticipants.SingleAsync(item => item.CampaignId == recurring.Id && item.UserId == peer);
        db.CampaignSessionAbsences.Add(new CampaignSessionAbsence { SessionId = absentPeer.Id, ParticipantId = peerParticipant.Id });
        await db.SaveChangesAsync();
        return (game.Id, recurring.Id);
    }

    private static void AddParticipation(AppDbContext db, long campaign, long user, DateTime startedAt)
    {
        var participant = new CampaignParticipant { CampaignId = campaign, UserId = user };
        participant.Periods.Add(new CampaignParticipationPeriod
        {
            StartedOn = FirstStart,
            StartedAt = startedAt,
            StartedByUserId = user,
            StartCause = CampaignHistoryCause.CampaignCreation,
        });
        db.CampaignParticipants.Add(participant);
    }

    private static CampaignMasterAssignment Master(long campaign, long user, DateTime startedAt) => new()
    {
        CampaignId = campaign,
        UserId = user,
        StartedOn = FirstStart,
        StartedAt = startedAt,
        StartedByUserId = user,
        StartCause = CampaignHistoryCause.CampaignCreation,
    };

    private static async Task<PagedResponse<UserRecapResponse>> ReadAsync(HttpClient client, string path = Recaps) =>
        Assert.IsType<PagedResponse<UserRecapResponse>>(await client.GetFromJsonAsync<PagedResponse<UserRecapResponse>>(path));

    private static async Task AssertNotificationAsync(HttpClient client, long id)
    {
        using var inbox = await client.GetFromJsonAsync<JsonDocument>("/api/notifications");
        Assert.NotNull(inbox);
        var item = Assert.Single(inbox.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("YearlyRecapReady", item.GetProperty("kind").GetString());
        var context = item.GetProperty("context");
        Assert.Equal(id, context.GetProperty("recapId").GetInt64());
        Assert.Equal(2027, context.GetProperty("year").GetInt32());
        Assert.Equal(2, context.EnumerateObject().Count());
    }
}
