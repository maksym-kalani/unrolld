using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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

        var filteredRoute = $"{Route}?id={recurring.Id}";
        using var read = await reader.GetAsync(filteredRoute);
        Assert.True(read.Headers.CacheControl?.NoStore);
        var filtered = await read.Content.ReadFromJsonAsync<PagedResponse<CampaignResponse>>();
        Assert.NotNull(filtered);
        Assert.Equal(1, filtered.TotalCount);
        var current = Assert.Single(filtered.Items);
        Assert.Equal(recurring.Id, current.Id);
        Assert.Equal("Ongoing", current.Status);
        Assert.Equal(gameId, current.GameId);
        Assert.Equal(creator.Id, current.CreatorUserId);
        Assert.Equal(creator.Id, current.MasterUserId);
        Assert.Equal(creator.Id, Assert.Single(current.UserIds));
        using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        var item = json.RootElement.GetProperty("items")[0];
        foreach (var removed in new[] { "isGameAvailable", "participants", "masterAssignments", "completions", "history" })
            Assert.False(item.TryGetProperty(removed, out _));

        foreach (var created in new[] { oneshot, recurring })
        {
            Assert.Equal(creator.Id, created.CreatorUserId);
            Assert.Equal(creator.Id, created.MasterUserId);
            Assert.Equal(creator.Id, Assert.Single(created.UserIds));
            var history = await ReadHistoryAsync(reader, created.Id);
            Assert.Equal(3, history.TotalCount);
            Assert.Equal(20, history.PageSize);
            Assert.Equal<string>(["CampaignCreated", "CampaignParticipationStarted", "CampaignMasterAssigned"],
                history.Items.Select(entry => entry.Kind));
            Assert.Equal(created.IsOneshot, history.Items[0].Context.InitialIsOneshot);
            Assert.Equal(creator.Id, history.Items[1].Context.ParticipantUserId);
            Assert.Equal(creator.Id, history.Items[2].Context.MasterUserId);
            Assert.All(history.Items, entry =>
            {
                Assert.Equal(creator.Id, entry.ActorUserId);
                Assert.Equal(StartDate, entry.EffectiveOn);
                Assert.Equal(created.CreatedAt, entry.RecordedAt);
            });
        }

        using var staffRead = await staff.GetAsync(filteredRoute);
        Assert.Equal(await read.Content.ReadAsStringAsync(), await staffRead.Content.ReadAsStringAsync());
        using var anonymousCreate = await anonymous.PostAsync(Route, null);
        using var anonymousList = await anonymous.GetAsync(Route);
        using var anonymousHistory = await anonymous.GetAsync($"{Route}/{recurring.Id}/history");
        await HttpAssert.ProblemAsync(anonymousCreate, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(anonymousList, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(anonymousHistory, HttpStatusCode.Unauthorized);
        using var removedDetail = await reader.GetAsync($"{Route}/{recurring.Id}");
        Assert.Equal(HttpStatusCode.NotFound, removedDetail.StatusCode);
        var missingId = Guid.NewGuid();
        using var missing = await reader.GetAsync($"{Route}/{missingId}/history");
        await HttpAssert.ProblemAsync(missing, HttpStatusCode.NotFound);
        var noMatch = await reader.GetFromJsonAsync<PagedResponse<CampaignResponse>>($"{Route}?id={missingId}");
        Assert.NotNull(noMatch);
        Assert.Empty(noMatch.Items);
        Assert.Equal(0, noMatch.TotalCount);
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
            period.EndedByUserId = creator.Id;
            period.EndCause = CampaignHistoryCause.AccountDeletion;
            var assignment = campaign.MasterAssignments.Single();
            assignment.EndedAt = assignment.StartedAt;
            assignment.EndedOn = assignment.StartedOn;
            assignment.EndedByUserId = creator.Id;
            await db.SaveChangesAsync();
        }

        var filters = $"Name=%20cREW_%25&MemberUserId={creator.Id}&GameId={game}&Status=Ongoing";
        var page = await other.GetFromJsonAsync<PagedResponse<CampaignResponse>>($"{Route}?{filters}&PageSize=1");
        Assert.NotNull(page);
        Assert.Equal(2, page.TotalCount);
        Assert.True(page.HasNextPage);
        Assert.Equal(new[] { first.Id, second.Id }.Min(), Assert.Single(page.Items).Id);
        var exact = await other.GetFromJsonAsync<PagedResponse<CampaignResponse>>($"{Route}?{filters}&id={second.Id}&pageSize=1");
        Assert.NotNull(exact);
        Assert.Equal(1, exact.TotalCount);
        Assert.Equal(second.Id, Assert.Single(exact.Items).Id);
        var excluded = await other.GetFromJsonAsync<PagedResponse<CampaignResponse>>($"{Route}?{filters}&id={former.Id}");
        Assert.NotNull(excluded);
        Assert.Equal(0, excluded.TotalCount);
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
        if (alreadyEnded)
        {
            await using var db = Environment.CreateDbContext();
            await db.Campaigns.Where(c => c.Id == campaign.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.Status, CampaignStatus.Ended));
            db.CampaignCompletions.Add(new CampaignCompletion
            {
                Id = Guid.NewGuid(),
                CampaignId = campaign.Id,
                ActorUserId = creator.Id,
                CompletedOn = StartDate.AddDays(1),
                RecordedAt = _clock.Now.AddDays(1).UtcDateTime,
                PreviousStatus = CampaignStatus.Ongoing,
                Cause = CampaignHistoryCause.ManualCompletion,
            });
            await db.SaveChangesAsync();
        }

        _clock.Now = _clock.Now.AddDays(3);
        using var hide = await admin.DeleteAsync($"/api/games/{gameId}");
        Assert.Equal(HttpStatusCode.NoContent, hide.StatusCode);
        using var deletion = await admin.DeleteAsync($"/api/users/{creator.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        var page = await admin.GetFromJsonAsync<PagedResponse<CampaignResponse>>($"{Route}?id={campaign.Id}");
        Assert.NotNull(page);
        var current = Assert.Single(page.Items);
        Assert.Equal(gameId, current.GameId);
        Assert.Equal("Ended", current.Status);
        Assert.Equal(creator.Id, current.CreatorUserId);
        Assert.Null(current.MasterUserId);
        Assert.Empty(current.UserIds);

        var history = await ReadHistoryAsync(admin, campaign.Id);
        Assert.Equal(6, history.TotalCount);
        var periodEnd = Assert.Single(history.Items, entry => entry.Kind == "CampaignParticipationEnded");
        Assert.Equal(creator.Id, periodEnd.Context.ParticipantUserId);
        Assert.Equal("AccountDeletion", periodEnd.Context.Cause);
        var masterEnd = Assert.Single(history.Items, entry => entry.Kind == "CampaignMasterAssignmentEnded");
        Assert.Equal(creator.Id, masterEnd.Context.MasterUserId);
        Assert.Equal("AccountDeletionWithoutSuccessor", masterEnd.Context.Cause);
        Assert.All(new[] { periodEnd, masterEnd }, entry =>
        {
            Assert.Equal(administrator.Id, entry.ActorUserId);
            Assert.Equal(StartDate.AddDays(3), entry.EffectiveOn);
            Assert.Equal(_clock.Now.UtcDateTime, entry.RecordedAt);
        });
        var completion = Assert.Single(history.Items, entry => entry.Kind == "CampaignCompleted");
        Assert.Equal("Ongoing", completion.Context.PreviousStatus);
        Assert.Equal("Ended", completion.Context.NewStatus);
        Assert.Equal(alreadyEnded ? "ManualCompletion" : "LastParticipantAccountDeletion", completion.Context.Cause);
        Assert.Equal(alreadyEnded ? creator.Id : administrator.Id, completion.ActorUserId);
        Assert.Equal(StartDate.AddDays(alreadyEnded ? 1 : 3), completion.EffectiveOn);
        Assert.Equal(alreadyEnded ? _clock.Now.AddDays(-2).UtcDateTime : _clock.Now.UtcDateTime, completion.RecordedAt);
        Assert.Contains(history.Items, entry => entry.Kind == "CampaignCreated" && entry.ActorUserId == creator.Id);
        await using var stored = Environment.CreateDbContext();
        Assert.False(await stored.Notifications.AnyAsync());
    }

    [Fact]
    public async Task GetHistory_OnPagedFacts_SortsAndSuppressesTransferEndInDatabase()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Campaign", false);
        await using (var db = Environment.CreateDbContext())
        {
            var assignment = await db.CampaignMasterAssignments.SingleAsync();
            assignment.EndedOn = StartDate.AddDays(1);
            assignment.EndedAt = campaign.CreatedAt.AddHours(1);
            assignment.EndedByUserId = creator.Id;
            db.CampaignParticipants.Add(new CampaignParticipant
            {
                Id = Guid.NewGuid(),
                CampaignId = campaign.Id,
                UserId = member.Id,
                Periods =
                {
                    new CampaignParticipationPeriod
                    {
                        Id = Guid.NewGuid(),
                        StartedOn = StartDate,
                        StartedAt = campaign.CreatedAt.AddHours(2),
                        StartedByUserId = member.Id,
                        StartCause = CampaignHistoryCause.InvitationAccepted,
                    },
                },
            });
            await db.SaveChangesAsync();
            db.CampaignMasterAssignments.Add(new CampaignMasterAssignment
            {
                Id = Guid.NewGuid(),
                CampaignId = campaign.Id,
                UserId = member.Id,
                StartedOn = assignment.EndedOn.Value,
                StartedAt = assignment.EndedAt.Value,
                StartedByUserId = creator.Id,
                StartCause = CampaignHistoryCause.ManualTransfer,
                PreviousAssignmentId = assignment.Id,
            });
            await db.SaveChangesAsync();
        }

        var statements = new ConcurrentQueue<string>();
        _query.BeforeRead = sql =>
        {
            statements.Enqueue(sql);
            return Task.CompletedTask;
        };
        var first = await ReadHistoryAsync(owner, campaign.Id, "?pageSize=2");
        var second = await ReadHistoryAsync(owner, campaign.Id, "?page=2&pageSize=2");
        var third = await ReadHistoryAsync(owner, campaign.Id, "?page=3&pageSize=2");
        var beyond = await ReadHistoryAsync(owner, campaign.Id, "?page=4&pageSize=2");
        Assert.All(new[] { first, second, third, beyond }, page => Assert.Equal(5, page.TotalCount));
        Assert.Empty(beyond.Items);
        Assert.True(first.HasNextPage);
        Assert.False(third.HasNextPage);
        Assert.True(beyond.HasPreviousPage);
        Assert.Equal<string>(["CampaignMasterChanged", "CampaignParticipationStarted"], first.Items.Select(item => item.Kind));
        Assert.Equal(creator.Id, first.Items[0].Context.PreviousMasterUserId);
        Assert.Equal(member.Id, first.Items[0].Context.NewMasterUserId);
        Assert.Equal("ManualTransfer", first.Items[0].Context.Cause);
        Assert.Equal(member.Id, first.Items[1].Context.ParticipantUserId);
        Assert.Equal<string>(["CampaignCreated", "CampaignParticipationStarted"], second.Items.Select(item => item.Kind));
        Assert.Equal("CampaignMasterAssigned", Assert.Single(third.Items).Kind);
        Assert.Contains(statements, sql => sql.Contains("count(*)", StringComparison.OrdinalIgnoreCase)
            && sql.Contains("UNION ALL", StringComparison.Ordinal));
        Assert.Contains(statements, sql => sql.Contains("UNION ALL", StringComparison.Ordinal)
            && sql.Contains("ORDER BY", StringComparison.Ordinal) && sql.Contains("LIMIT", StringComparison.Ordinal)
            && sql.Contains("OFFSET", StringComparison.Ordinal));

        using var raw = await owner.GetAsync($"{Route}/{campaign.Id}/history?pageSize=1");
        Assert.True(raw.Headers.CacheControl?.NoStore);
        using var json = JsonDocument.Parse(await raw.Content.ReadAsStringAsync());
        Assert.Equal<string>(["actorUserId", "context", "effectiveOn", "kind", "recordedAt"],
            json.RootElement.GetProperty("items")[0].EnumerateObject().Select(property => property.Name).Order());
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=101")]
    [InlineData("page=2147483647&pageSize=100")]
    public async Task GetHistory_OnInvalidPage_ReturnsValidationError(string query)
    {
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        using var response = await client.GetAsync($"{Route}/{Guid.NewGuid()}/history?{query}");
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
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
        Assert.False(await db.CampaignLifecycleChanges.AnyAsync());
        if (!deleteAccount)
            Assert.Equal(concurrencyStamp, (await db.Users.AsNoTracking().SingleAsync(user => user.Id == creator.Id)).ConcurrencyStamp);
    }

    [Fact]
    public async Task Create_OnHistorySaveFailure_RollsBackCampaignAndAccountWrite()
    {
        var creator = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        var gameId = await AddGameAsync();
        await using var db = Environment.CreateDbContext();
        var stamp = (await db.Users.AsNoTracking().SingleAsync(user => user.Id == creator.Id)).ConcurrencyStamp;
        _save.BeforeSave = context => context.ChangeTracker.Entries<CampaignLifecycleChange>().Any()
            ? Task.FromException(new InvalidOperationException("Injected campaign history save failure."))
            : Task.CompletedTask;

        using var response = await owner.PostAsJsonAsync(Route,
            new CreateCampaignRequest { Name = "Campaign", GameId = gameId, IsOneshot = true });
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.False(await db.Campaigns.AnyAsync());
        Assert.False(await db.CampaignLifecycleChanges.AnyAsync());
        Assert.Equal(stamp, (await db.Users.AsNoTracking().SingleAsync(user => user.Id == creator.Id)).ConcurrencyStamp);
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
        var period = await db.CampaignParticipationPeriods.AsNoTracking().SingleAsync();
        Assert.Null(period.EndedAt);
        Assert.Null(period.EndedByUserId);
        Assert.Null(period.EndCause);
        var assignment = await db.CampaignMasterAssignments.AsNoTracking().SingleAsync();
        Assert.Null(assignment.EndedAt);
        Assert.Null(assignment.EndedByUserId);
        Assert.False(await db.CampaignCompletions.AnyAsync());
        Assert.Equal(3, (await ReadHistoryAsync(admin, campaign.Id)).TotalCount);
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
        Assert.Equal($"{Route}?id={campaign.Id}", response.Headers.Location?.PathAndQuery);
        return campaign;
    }

    private static async Task<PagedResponse<CampaignHistoryItem>> ReadHistoryAsync(HttpClient client, Guid id,
        string query = "")
    {
        var page = await client.GetFromJsonAsync<PagedResponse<CampaignHistoryItem>>($"{Route}/{id}/history{query}");
        Assert.NotNull(page);
        return page;
    }

    private sealed class CampaignClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 2, 1, 30, 0, TimeSpan.Zero);

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
