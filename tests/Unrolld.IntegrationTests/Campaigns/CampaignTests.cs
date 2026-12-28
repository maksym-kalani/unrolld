using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Campaigns;

public sealed class CampaignTests : IntegrationTestBase
{
    private const string Route = "/api/campaigns";
    private static readonly DateOnly StartDate = new(2026, 1, 1);
    private readonly CampaignClock _clock = new();
    private readonly SaveProbe _save = new();
    private readonly QueryProbe _query = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Interceptors.Add(_save);
        Environment.Interceptors.Add(_query);
        Environment.ConfigureServices = services =>
        {
            services.AddSingleton<TimeProvider>(_clock);
            services.AddSingleton(DateTimeZoneProviders.Tzdb["America/New_York"]);
        };
    }

    [Fact]
    public async Task Create_OnEitherModeAndDuplicateName_SavesTheInitialStateAndAllowsSignedInReads()
    {
        var creator = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var anonymous = Environment.CreateClient();
        var gameId = await AddGameAsync();
        var name = " " + new string('x', 196) + "🚀 ";

        var oneshot = await CreateAsync(owner, gameId, name, true);
        var recurring = await CreateAsync(owner, gameId, name, false);
        Assert.NotEqual(oneshot.Id, recurring.Id);
        Assert.True(oneshot.IsOneshot);
        Assert.False(recurring.IsOneshot);
        Assert.Equal(name, recurring.Name);
        Assert.Equal(_clock.Now.UtcDateTime, recurring.CreatedAt);

        using var read = await reader.GetAsync($"{Route}/{recurring.Id}");
        Assert.True(read.Headers.CacheControl?.NoStore);
        var detail = await read.Content.ReadFromJsonAsync<CampaignDetailResponse>();
        Assert.NotNull(detail);
        Assert.Equal("Ongoing", detail.Status);
        Assert.True(detail.IsGameAvailable);
        Assert.Equal(gameId, detail.GameId);
        Assert.Equal(creator.Id, detail.CreatorUserId);
        Assert.Equal(creator.Id, detail.MasterUserId);
        var participant = Assert.Single(detail.Participants);
        Assert.Equal(creator.Id, participant.UserId);
        var period = Assert.Single(participant.Periods);
        var master = Assert.Single(detail.MasterAssignments);
        Assert.Equal(creator.Id, master.UserId);
        Assert.Equal(StartDate, period.StartedOn);
        Assert.Equal(StartDate, master.StartedOn);
        Assert.Equal(recurring.CreatedAt, period.StartedAt);
        Assert.Equal(recurring.CreatedAt, master.StartedAt);
        Assert.Null(period.EndedAt);
        Assert.Null(master.EndedAt);
        Assert.Empty(detail.Completions);

        var page = await staff.GetFromJsonAsync<PagedResponse<CampaignResponse>>(Route);
        Assert.NotNull(page);
        Assert.Equal(2, page.TotalCount);
        using var staffDetail = await staff.GetAsync($"{Route}/{recurring.Id}");
        Assert.Equal(await read.Content.ReadAsStringAsync(), await staffDetail.Content.ReadAsStringAsync());
        using var anonymousCreate = await anonymous.PostAsync(Route, null);
        using var anonymousList = await anonymous.GetAsync(Route);
        using var anonymousDetail = await anonymous.GetAsync($"{Route}/{recurring.Id}");
        await HttpAssert.ProblemAsync(anonymousCreate, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(anonymousList, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(anonymousDetail, HttpStatusCode.Unauthorized);
        using var missing = await reader.GetAsync($"{Route}/{Guid.NewGuid()}");
        await HttpAssert.ProblemAsync(missing, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_OnInvalidInputOrUnavailableGame_LeavesNoCampaign()
    {
        using var creator = await Environment.CreateAuthenticatedClientAsync("User");
        var hidden = await AddGameAsync(hidden: true);
        var available = await AddGameAsync();
        CreateCampaignRequest[] invalid =
        [
            new() { Name = " \t", GameId = available, IsOneshot = true },
            new() { Name = "a\0b", GameId = available, IsOneshot = true },
            new() { Name = new string('x', 199) + "🚀", GameId = available, IsOneshot = true },
            new() { Name = "Missing mode", GameId = available },
            new() { Name = "Missing game", IsOneshot = false },
        ];
        foreach (var request in invalid)
        {
            using var response = await creator.PostAsJsonAsync(Route, request);
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        }

        foreach (var gameId in new[] { hidden, Guid.NewGuid() })
        {
            using var response = await creator.PostAsJsonAsync(Route,
                new CreateCampaignRequest { Name = "Campaign", GameId = gameId, IsOneshot = false });
            await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
        }

        await using var db = Environment.CreateDbContext();
        Assert.False(await db.Campaigns.AnyAsync());
        Assert.False(await db.CampaignParticipants.AnyAsync());
    }

    [Fact]
    public async Task Query_OnCombinedFiltersAndLiteralName_CountsOnlyCurrentMatchesBeforePaging()
    {
        var creator = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var other = await Environment.CreateAuthenticatedClientAsync("User");
        var game = await AddGameAsync();
        var otherGame = await AddGameAsync();
        var first = await CreateAsync(owner, game, "  Crew_%", true);
        _clock.Now = _clock.Now.AddHours(1);
        var second = await CreateAsync(owner, game, "  Crew_%", false);
        var former = await CreateAsync(owner, game, "  Crew_%", false);
        await CreateAsync(owner, game, "Crew_%", false);
        await CreateAsync(other, game, "  Crew_%", true);
        await CreateAsync(owner, otherGame, "  Crew_%", true);
        await CreateAsync(owner, game, "  CrewAB", true);
        await using (var db = Environment.CreateDbContext())
        {
            var campaign = await db.Campaigns.Include(c => c.Participants).ThenInclude(p => p.Periods)
                .Include(c => c.MasterAssignments).AsSplitQuery().SingleAsync(c => c.Id == former.Id);
            campaign.Status = CampaignStatus.Ended;
            var period = campaign.Participants.Single().Periods.Single();
            period.EndedAt = period.StartedAt;
            period.EndedOn = period.StartedOn;
            var assignment = campaign.MasterAssignments.Single();
            assignment.EndedAt = assignment.StartedAt;
            assignment.EndedOn = assignment.StartedOn;
            await db.SaveChangesAsync();
        }

        var filters = $"Name=%20cREW_%25&MemberUserId={creator.Id}&GameId={game}&Status=Ongoing";
        var page = await other.GetFromJsonAsync<PagedResponse<CampaignResponse>>($"{Route}?{filters}&PageSize=1");
        Assert.NotNull(page);
        Assert.Equal(2, page.TotalCount);
        Assert.True(page.HasNextPage);
        Assert.Equal(new[] { first.Id, second.Id }.Min(), Assert.Single(page.Items).Id);
        var sorted = await other.GetFromJsonAsync<PagedResponse<CampaignResponse>>(
            $"{Route}?{filters}&SortBy=CreatedAt&SortDirection=Desc");
        Assert.NotNull(sorted);
        Assert.Equal(new[] { second.Id, first.Id }, sorted.Items.Select(item => item.Id));
        var last = await other.GetFromJsonAsync<PagedResponse<CampaignResponse>>(
            $"{Route}?{filters}&SortBy=CreatedAt&SortDirection=Desc&Page=3&PageSize=1");
        Assert.NotNull(last);
        Assert.Empty(last.Items);
        Assert.Equal(2, last.TotalCount);
        var ended = await other.GetFromJsonAsync<PagedResponse<CampaignResponse>>(
            $"{Route}?GameId={game}&MemberUserId={creator.Id}&Status=Ended");
        Assert.NotNull(ended);
        Assert.Equal(0, ended.TotalCount);
        using var invalid = await other.GetAsync($"{Route}?Status=9");
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteAccount_OnSoleParticipant_PreservesHistoryWithoutSendingNotifications(bool alreadyEnded)
    {
        var creator = await Environment.CreateActorAsync("User");
        var administrator = await Environment.CreateActorAsync("Admin");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var admin = Environment.CreateBearerClient(await Environment.LoginAsync(administrator));
        var gameId = await AddGameAsync();
        var campaign = await CreateAsync(owner, gameId, "Campaign", false);
        var previousId = Guid.NewGuid();
        await using (var db = Environment.CreateDbContext())
        {
            if (alreadyEnded)
                await db.Campaigns.Where(c => c.Id == campaign.Id).ExecuteUpdateAsync(set => set.SetProperty(c => c.Status, CampaignStatus.Ended));
            var participantId = await db.CampaignParticipants.Where(p => p.CampaignId == campaign.Id).Select(p => p.Id).SingleAsync();
            for (var daysAgo = 21; daysAgo > 0; daysAgo--)
            {
                var date = StartDate.AddDays(-daysAgo);
                var recorded = _clock.Now.AddDays(-daysAgo).UtcDateTime;
                db.CampaignParticipationPeriods.Add(new CampaignParticipationPeriod
                {
                    Id = Guid.NewGuid(),
                    ParticipantId = participantId,
                    StartedOn = date,
                    StartedAt = recorded,
                    EndedOn = date,
                    EndedAt = recorded,
                });
                db.CampaignMasterAssignments.Add(new CampaignMasterAssignment
                {
                    Id = Guid.NewGuid(),
                    CampaignId = campaign.Id,
                    UserId = creator.Id,
                    StartedOn = date,
                    StartedAt = recorded,
                    EndedOn = date,
                    EndedAt = recorded,
                });
            }
            db.CampaignCompletions.Add(new CampaignCompletion
            {
                Id = previousId,
                CampaignId = campaign.Id,
                ActorUserId = creator.Id,
                CompletedOn = StartDate.AddDays(-1),
                RecordedAt = _clock.Now.AddDays(-1).UtcDateTime,
            });
            await db.SaveChangesAsync();
        }

        _clock.Now = _clock.Now.AddDays(3);
        using var hide = await admin.DeleteAsync($"/api/games/{gameId}");
        Assert.Equal(HttpStatusCode.NoContent, hide.StatusCode);
        using var deletion = await admin.DeleteAsync($"/api/users/{creator.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        var detail = await admin.GetFromJsonAsync<CampaignDetailResponse>($"{Route}/{campaign.Id}");
        Assert.NotNull(detail);
        Assert.False(detail.IsGameAvailable);
        Assert.Equal(gameId, detail.GameId);
        Assert.Equal("Ended", detail.Status);
        Assert.Equal(creator.Id, detail.CreatorUserId);
        Assert.Null(detail.MasterUserId);
        var participant = Assert.Single(detail.Participants);
        Assert.Equal(creator.Id, participant.UserId);
        Assert.Equal(22, participant.Periods.Count);
        Assert.Equal(22, detail.MasterAssignments.Count);
        Assert.Equal(StartDate.AddDays(-21), participant.Periods[0].EndedOn);
        Assert.Equal(StartDate.AddDays(-21), detail.MasterAssignments[0].EndedOn);
        var period = participant.Periods[^1];
        var master = detail.MasterAssignments[^1];
        Assert.Equal(StartDate.AddDays(3), period.EndedOn);
        Assert.Equal(period.EndedOn, master.EndedOn);
        Assert.Equal(_clock.Now.UtcDateTime, period.EndedAt);
        Assert.Equal(period.EndedAt, master.EndedAt);
        Assert.Equal(previousId, detail.Completions[0].Id);
        Assert.Equal(alreadyEnded ? 1 : 2, detail.Completions.Count);
        if (!alreadyEnded)
        {
            Assert.Equal(administrator.Id, detail.Completions[1].ActorUserId);
            Assert.Equal(period.EndedOn, detail.Completions[1].CompletedOn);
            Assert.Equal(period.EndedAt, detail.Completions[1].RecordedAt);
        }
        await using var stored = Environment.CreateDbContext();
        Assert.False(await stored.Notifications.AnyAsync());

        using var restore = await admin.PostAsync($"/api/games/{gameId}/restore", null);
        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
        var restored = await admin.GetFromJsonAsync<CampaignDetailResponse>($"{Route}/{campaign.Id}");
        Assert.NotNull(restored);
        Assert.True(restored.IsGameAvailable);
        Assert.Equal(gameId, restored.GameId);
    }

    [Fact]
    public async Task GetById_OnDeletionBetweenSplitReads_ReturnsOneConsistentSnapshot()
    {
        var creator = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Campaign", false);
        var gate = new AsyncGate();
        int armed = 1;
        _query.BeforeRead = sql => sql.Contains("\"CampaignParticipants\"", StringComparison.Ordinal)
            && Interlocked.Exchange(ref armed, 0) == 1 ? gate.EnterAsync() : Task.CompletedTask;

        var pending = admin.GetFromJsonAsync<CampaignDetailResponse>($"{Route}/{campaign.Id}");
        try
        {
            await gate.Arrived;
            using var deletion = await admin.DeleteAsync($"/api/users/{creator.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        var before = await pending;
        Assert.NotNull(before);
        Assert.Equal("Ongoing", before.Status);
        Assert.Equal(creator.Id, before.MasterUserId);
        Assert.Null(Assert.Single(Assert.Single(before.Participants).Periods).EndedAt);
        Assert.Null(Assert.Single(before.MasterAssignments).EndedAt);
        Assert.Empty(before.Completions);

        var after = await admin.GetFromJsonAsync<CampaignDetailResponse>($"{Route}/{campaign.Id}");
        Assert.NotNull(after);
        Assert.Equal("Ended", after.Status);
        Assert.Null(after.MasterUserId);
        Assert.Single(after.Completions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_OnConcurrentGameOrAccountDeletion_RollsBackTheCampaign(bool deleteAccount)
    {
        var creator = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var gameId = await AddGameAsync();
        await using var db = Environment.CreateDbContext();
        var concurrencyStamp = (await db.Users.AsNoTracking().SingleAsync(user => user.Id == creator.Id)).ConcurrencyStamp;
        var gate = new AsyncGate();
        int armed = 1;
        _save.BeforeSave = context =>
        {
            var atGate = deleteAccount
                ? context.ChangeTracker.Entries<User>().Any(item => item.Entity.Id == creator.Id)
                : context.ChangeTracker.Entries<Campaign>().Any(item => item.State == EntityState.Added);
            return atGate && Interlocked.Exchange(ref armed, 0) == 1 ? gate.EnterAsync() : Task.CompletedTask;
        };

        var pending = owner.PostAsJsonAsync(Route, new CreateCampaignRequest { Name = "Race", GameId = gameId, IsOneshot = true });
        try
        {
            await gate.Arrived;
            using var deletion = await admin.DeleteAsync(deleteAccount ? $"/api/users/{creator.Id}" : $"/api/games/{gameId}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var response = await pending;
        await HttpAssert.ProblemAsync(response, deleteAccount ? HttpStatusCode.Unauthorized : HttpStatusCode.Conflict);
        Assert.False(await db.Campaigns.AnyAsync());
        Assert.False(await db.CampaignParticipants.AnyAsync());
        Assert.False(await db.CampaignParticipationPeriods.AnyAsync());
        Assert.False(await db.CampaignMasterAssignments.AnyAsync());
        if (!deleteAccount)
            Assert.Equal(concurrencyStamp, (await db.Users.AsNoTracking().SingleAsync(user => user.Id == creator.Id)).ConcurrencyStamp);
    }

    [Fact]
    public async Task DeleteAccount_OnCampaignVersionConflict_RollsBackEvenWhenAlreadyEnded()
    {
        var creator = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Campaign", true);
        await using var db = Environment.CreateDbContext();
        await db.Campaigns.Where(c => c.Id == campaign.Id).ExecuteUpdateAsync(set => set.SetProperty(c => c.Status, CampaignStatus.Ended));
        var gate = new AsyncGate();
        _save.BeforeSave = context => context.ChangeTracker.Entries<CampaignParticipationPeriod>()
            .Any(item => item.Entity.EndedAt != null) ? gate.EnterAsync() : Task.CompletedTask;

        var deletion = admin.DeleteAsync($"/api/users/{creator.Id}");
        try
        {
            await gate.Arrived;
            await db.Campaigns.Where(c => c.Id == campaign.Id).ExecuteUpdateAsync(set => set.SetProperty(c => c.IsOneshot, false));
        }
        finally
        {
            gate.Release();
        }
        using var response = await deletion;
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Null((await db.Users.AsNoTracking().SingleAsync(user => user.Id == creator.Id)).DeletedAt);
        Assert.Null((await db.CampaignParticipationPeriods.AsNoTracking().SingleAsync()).EndedAt);
        Assert.Null((await db.CampaignMasterAssignments.AsNoTracking().SingleAsync()).EndedAt);
        Assert.False(await db.CampaignCompletions.AnyAsync());
        using var stillAuthorized = await owner.GetAsync(Route);
        Assert.Equal(HttpStatusCode.OK, stillAuthorized.StatusCode);
    }

    private async Task<Guid> AddGameAsync(bool hidden = false)
    {
        var game = new Game
        {
            Id = Guid.NewGuid(),
            Name = "Catalog game",
            CreatedAt = DateTime.UnixEpoch,
            DeletedAt = hidden ? DateTime.UnixEpoch.AddDays(1) : null,
        };
        await using var db = Environment.CreateDbContext();
        db.Games.Add(game);
        await db.SaveChangesAsync();
        return game.Id;
    }

    private static async Task<CampaignResponse> CreateAsync(HttpClient client, Guid gameId, string name, bool isOneshot)
    {
        using var response = await client.PostAsJsonAsync(Route,
            new CreateCampaignRequest { Name = name, GameId = gameId, IsOneshot = isOneshot });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var campaign = await response.Content.ReadFromJsonAsync<CampaignResponse>();
        Assert.NotNull(campaign);
        Assert.Equal($"{Route}/{campaign.Id}", response.Headers.Location?.AbsolutePath);
        return campaign;
    }

    private sealed class CampaignClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 2, 1, 30, 0, TimeSpan.Zero);

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
