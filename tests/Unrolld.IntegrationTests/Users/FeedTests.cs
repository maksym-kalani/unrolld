using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Feed;
using Unrolld.Business.Models.Users;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class FeedTests : IntegrationTestBase
{
    private const string Path = "/api/feed";
    private static readonly DateTime EventTime = new(2026, 1, 3, 3, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly EventDay = new(2026, 1, 2);
    private readonly FeedClock _clock = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.ConfigureServices = services =>
    {
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton(DateTimeZoneProviders.Tzdb["America/New_York"]);
    };

    [Fact]
    public async Task Query_OnPrivateRead_RequiresPermissionAndValidPaging()
    {
        using var viewer = await Environment.CreateAuthenticatedClientAsync("User");
        using var anonymous = Environment.CreateClient();
        using var noRole = await Environment.CreateRoleClientAsync(string.Empty);

        using var read = await viewer.GetAsync(Path);
        using var unauthenticated = await anonymous.GetAsync(Path);
        using var forbidden = await noRole.GetAsync(Path);
        using var invalid = await viewer.GetAsync($"{Path}?pageSize=101");
        using var overflow = await viewer.GetAsync($"{Path}?page={int.MaxValue}");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.True(read.Headers.CacheControl?.NoStore);
        var page = Assert.IsType<PagedResponse<FeedItemResponse>>(
            await read.Content.ReadFromJsonAsync<PagedResponse<FeedItemResponse>>());
        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
        Assert.Equal(20, page.PageSize);
        await HttpAssert.ProblemAsync(unauthenticated, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(forbidden, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(overflow, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Query_OnMixedActivity_PagesByInstanceDateAndAttributesCompletionByRecordedTime()
    {
        var viewer = await Environment.CreateActorAsync("User");
        var manager = await Environment.CreateActorAsync("User");
        var joined = await Environment.CreateActorAsync("User");
        var departed = await Environment.CreateActorAsync("User");
        using var reader = Environment.CreateBearerClient(await Environment.LoginAsync(viewer));
        using var other = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var db = Environment.CreateDbContext();
        var game = await AddGameAsync(db);
        var campaign = await AddCampaignAsync(db, game.Id, manager.Id, oneshot: true);
        var logo = await AddPictureAsync(db, manager.Id);
        game.LogoId = logo.Id;
        db.UserFollows.AddRange(new UserFollow { FollowerId = viewer.Id, FollowedId = joined.Id },
            new UserFollow { FollowerId = viewer.Id, FollowedId = departed.Id });
        db.CampaignParticipants.AddRange(Participant(campaign.Id, joined.Id, EventDay, EventTime, invited: true),
            Participant(campaign.Id, departed.Id, EventDay.AddDays(-1), EventTime.AddDays(-1), ended: EventTime),
            Participant(campaign.Id, manager.Id, EventDay.AddDays(-1), EventTime.AddDays(-1)));
        db.CampaignCompletions.AddRange(Completion(campaign.Id, manager.Id, CampaignHistoryCause.ManualCompletion),
            Completion(campaign.Id, manager.Id, CampaignHistoryCause.LastParticipantAccountDeletion));
        db.CampaignSessions.Add(new CampaignSession { CampaignId = campaign.Id, Date = EventDay });
        var olderGame = await AddGameAsync(db);
        db.Reviews.AddRange(NewReview(game.Id, joined.Id, EventTime.AddMinutes(15)),
            NewReview(olderGame.Id, joined.Id, EventTime.AddHours(-23)));
        await db.SaveChangesAsync();

        var first = await ReadAsync(reader, "?pageSize=3");
        var second = await ReadAsync(reader, "?pageSize=3&page=2");
        var outsiders = await ReadAsync(other);

        Assert.Equal(6, first.TotalCount);
        Assert.Equal(6, second.TotalCount);
        Assert.Equal(["ReviewPosted", "CampaignJoined", "CampaignCompleted"], first.Items.Select(item => item.Kind));
        Assert.All(first.Items, item => Assert.Equal(joined.Id, item.UserId));
        Assert.Equal(EventTime, first.Items[2].RecordedAt);
        Assert.All(first.Items, item =>
        {
            var local = Assert.IsType<DateTimeOffset>(item.RecordedAtLocal);
            Assert.Equal(item.RecordedAt, local.UtcDateTime);
            Assert.Equal(TimeSpan.FromHours(-5), local.Offset);
            Assert.Equal(EventDay, DateOnly.FromDateTime(local.DateTime));
        });
        Assert.Equal(game.Id, first.Items[0].Context.GameId);
        Assert.Equal(game.Name, first.Items[0].Context.GameName);
        Assert.Equal(campaign.Id, first.Items[2].Context.CampaignId);
        Assert.Equal(campaign.Name, first.Items[2].Context.CampaignName);
        Assert.All(first.Items, item => Assert.Equal(logo.Id, item.Context.GameLogoId));
        var plays = second.Items.Take(2).ToArray();
        Assert.Equal(new[] { joined.Id, departed.Id }.Order(), plays.Select(item => item.UserId));
        Assert.All(plays, item =>
        {
            Assert.Equal("GameFirstPlayed", item.Kind);
            Assert.Equal(EventDay, item.PlayedOn);
            Assert.Null(item.RecordedAt);
            Assert.Null(item.RecordedAtLocal);
        });
        Assert.Equal(olderGame.Id, second.Items[2].Context.GameId);
        Assert.Equal("ReviewPosted", second.Items[2].Kind);
        Assert.Empty(outsiders.Items);

        game.DeletedAt = EventTime;
        await db.SaveChangesAsync();
        var retained = (await ReadAsync(reader)).Items.Where(item => item.Context.CampaignId == campaign.Id).ToArray();
        Assert.Equal(2, retained.Length);
        Assert.All(retained, item => Assert.Null(item.Context.GameLogoId));
    }

    [Fact]
    public async Task Query_OnVisibilityAndPictureChanges_UsesCurrentFollowAccountAndGameState()
    {
        var viewer = await Environment.CreateActorAsync("User");
        var author = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(viewer));
        await using var db = Environment.CreateDbContext();
        var game = await AddGameAsync(db);
        db.Reviews.Add(NewReview(game.Id, author.Id, EventTime));
        db.UserFollows.Add(new UserFollow { FollowerId = author.Id, FollowedId = viewer.Id });
        await db.SaveChangesAsync();

        Assert.Empty((await ReadAsync(client)).Items);
        using var follow = await client.PostAsJsonAsync("/api/users/me/following", new FollowUserRequest { UserId = author.Id });
        follow.EnsureSuccessStatusCode();
        using (var json = await client.GetFromJsonAsync<JsonDocument>(Path))
        {
            Assert.NotNull(json);
            var item = json.RootElement.GetProperty("items")[0];
            Assert.Equal(JsonValueKind.Null, item.GetProperty("profilePictureId").ValueKind);
            Assert.False(item.TryGetProperty("playedOn", out _));
        }

        var picture = await AddPictureAsync(db, author.Id);
        var user = await db.Users.SingleAsync(item => item.Id == author.Id);
        user.ProfilePictureId = picture.Id;
        game.LogoId = picture.Id;
        await db.SaveChangesAsync();
        var review = Assert.Single((await ReadAsync(client)).Items);
        Assert.Equal(picture.Id, review.ProfilePictureId);
        Assert.Equal(picture.Id, review.Context.GameLogoId);

        user.ProfilePictureId = null;
        game.DeletedAt = EventTime;
        await db.SaveChangesAsync();
        Assert.Equal(0, (await ReadAsync(client)).TotalCount);
        game.DeletedAt = null;
        var ban = new UserBan { UserId = author.Id, BannedAt = EventTime, BannedUntil = _clock.GetUtcNow().UtcDateTime.AddHours(1), Reason = "Test" };
        db.UserBans.Add(ban);
        await db.SaveChangesAsync();
        Assert.Equal(0, (await ReadAsync(client)).TotalCount);
        _clock.Now = _clock.Now.AddHours(1);
        Assert.Null(Assert.Single((await ReadAsync(client)).Items).ProfilePictureId);

        using var unfollow = await client.DeleteAsync($"/api/users/me/following/{author.Id}");
        unfollow.EnsureSuccessStatusCode();
        Assert.Empty((await ReadAsync(client)).Items);
    }

    [Fact]
    public async Task Query_OnAttendanceCorrections_MovesOrRemovesOneFirstPlayPerGame()
    {
        var viewer = await Environment.CreateActorAsync("User");
        var player = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(viewer));
        await using var db = Environment.CreateDbContext();
        var game = await AddGameAsync(db);
        var first = await AddCampaignAsync(db, game.Id, player.Id, oneshot: true);
        var second = await AddCampaignAsync(db, game.Id, player.Id, oneshot: false);
        db.UserFollows.Add(new UserFollow { FollowerId = viewer.Id, FollowedId = player.Id });
        db.CampaignParticipants.AddRange(Participant(first.Id, player.Id, EventDay, EventTime),
            Participant(second.Id, player.Id, EventDay, EventTime));
        var earliest = new CampaignSession { CampaignId = first.Id, Date = EventDay };
        var later = new CampaignSession { CampaignId = second.Id, Date = EventDay.AddDays(1) };
        db.CampaignSessions.AddRange(earliest, later);
        await db.SaveChangesAsync();

        Assert.Equal(EventDay, Assert.Single((await ReadAsync(client)).Items).PlayedOn);
        earliest.IsNotHeld = true;
        await db.SaveChangesAsync();
        Assert.Equal(later.Date, Assert.Single((await ReadAsync(client)).Items).PlayedOn);
        game.DeletedAt = EventTime;
        await db.SaveChangesAsync();
        Assert.Empty((await ReadAsync(client)).Items);
        game.DeletedAt = null;
        await db.SaveChangesAsync();
        Assert.Equal(later.Date, Assert.Single((await ReadAsync(client)).Items).PlayedOn);
        db.CampaignSessions.Remove(later);
        await db.SaveChangesAsync();
        Assert.Empty((await ReadAsync(client)).Items);
    }

    private static async Task<PagedResponse<FeedItemResponse>> ReadAsync(HttpClient client, string query = "") =>
        Assert.IsType<PagedResponse<FeedItemResponse>>(await client.GetFromJsonAsync<PagedResponse<FeedItemResponse>>(Path + query));

    private static async Task<Game> AddGameAsync(AppDbContext db)
    {
        var game = new Game { Name = "Catalog game", CreatedAt = EventTime.AddDays(-2) };
        db.Games.Add(game);
        await db.SaveChangesAsync();
        return game;
    }

    private static async Task<StoredFile> AddPictureAsync(AppDbContext db, long uploaderId)
    {
        var picture = new StoredFile
        {
            Kind = StoredFileKind.Picture,
            UploaderId = uploaderId,
            BlobKey = Guid.NewGuid(),
            FileName = "avatar.png",
            MediaType = "image/png",
            Size = 1,
            CreatedAt = EventTime,
        };
        db.StoredFiles.Add(picture);
        await db.SaveChangesAsync();
        return picture;
    }

    private static async Task<Campaign> AddCampaignAsync(AppDbContext db, long gameId, long creatorId, bool oneshot)
    {
        var campaign = new Campaign
        {
            Name = "Campaign",
            GameId = gameId,
            CreatorUserId = creatorId,
            IsOneshot = oneshot,
            Status = CampaignStatus.Ongoing,
            CreatedAt = EventTime.AddDays(-2),
        };
        db.Campaigns.Add(campaign);
        await db.SaveChangesAsync();
        return campaign;
    }

    private static CampaignParticipant Participant(long campaignId, long userId, DateOnly startedOn, DateTime startedAt,
        bool invited = false, DateTime? ended = null) => new()
        {
            CampaignId = campaignId,
            UserId = userId,
            Periods =
        {
            new CampaignParticipationPeriod
            {
                StartedOn = startedOn, StartedAt = startedAt, StartedByUserId = userId,
                StartCause = invited ? CampaignHistoryCause.InvitationAccepted : CampaignHistoryCause.CampaignCreation,
                EndedOn = ended.HasValue ? EventDay : null, EndedAt = ended, EndedByUserId = ended.HasValue ? userId : null,
                EndCause = ended.HasValue ? CampaignHistoryCause.VoluntaryDeparture : null,
            },
        },
        };

    private static CampaignCompletion Completion(long campaignId, long actorId, CampaignHistoryCause cause) => new()
    {
        CampaignId = campaignId,
        ActorUserId = actorId,
        CompletedOn = EventDay,
        RecordedAt = EventTime,
        PreviousStatus = CampaignStatus.Ongoing,
        Cause = cause,
    };

    private static Review NewReview(long gameId, long userId, DateTime createdAt) => new()
    {
        GameId = gameId,
        AuthorId = userId,
        Rating = 4,
        Text = "Good game",
        CreatedAt = createdAt,
    };

    private sealed class FeedClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 5, 12, 0, 0, TimeSpan.Zero);

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
