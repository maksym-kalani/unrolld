using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using Npgsql;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Campaigns;

public sealed class CampaignTests : IntegrationTestBase
{
    private const string Route = "/api/campaigns";
    private const string InvitationsRoute = "/api/users/me/invitations";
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
        using var anonymousSessions = await anonymous.GetAsync($"{Route}/{oneshot.Id}/sessions");
        await HttpAssert.ProblemAsync(anonymousSessions, HttpStatusCode.Unauthorized);
        var oneshotSessions = await ReadSessionsAsync(reader, oneshot.Id);
        var initialSession = Assert.Single(oneshotSessions.Items);
        Assert.NotEqual(0L, initialSession.Id);
        Assert.Null(initialSession.Date);
        Assert.Null(initialSession.MasterUserId);
        Assert.Equal("Planned", initialSession.Status);
        Assert.Equal(0, (await ReadSessionsAsync(reader, oneshot.Id, "?status=Held")).TotalCount);
        Assert.Null(oneshot.Schedule);
        Assert.NotNull(recurring.Schedule);
        Assert.Equal(StartDate, recurring.Schedule.TrackingStartDate);
        Assert.Equal<string>(["Thursday"], recurring.Schedule.Weekdays);
        Assert.NotNull(current.Schedule);
        Assert.Equal(StartDate, current.Schedule.TrackingStartDate);
        Assert.Equal(recurring.Schedule.Weekdays, current.Schedule.Weekdays);
        var reserve = (await ReadSessionsAsync(reader, recurring.Id)).Items;
        Assert.Equal(new DateOnly?[] { StartDate.AddDays(14), StartDate.AddDays(7), StartDate }, reserve.Select(item => item.Date));
        Assert.All(reserve, item => Assert.Equal("Planned", item.Status));
        await HttpAssert.ProblemAsync(anonymousCreate, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(anonymousList, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(anonymousHistory, HttpStatusCode.Unauthorized);
        using var removedDetail = await reader.GetAsync($"{Route}/{recurring.Id}");
        Assert.Equal(HttpStatusCode.NotFound, removedDetail.StatusCode);
        var missingId = 261L;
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
            new() { Name = "Early session", GameId = available, IsOneshot = true, OneshotSessionDate = StartDate.AddDays(-1) },
            new() { Name = "Recurring date", GameId = available, IsOneshot = false, OneshotSessionDate = StartDate },
            new() { Name = "Missing schedule", GameId = available, IsOneshot = false },
        ];
        foreach (var request in invalid)
        {
            using var response = await creator.PostAsJsonAsync(Route, request);
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        }

        foreach (var gameId in new[] { hidden, 262L })
        {
            using var response = await creator.PostAsJsonAsync(Route,
                new CreateCampaignRequest { Name = "Campaign", GameId = gameId, IsOneshot = true });
            await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
        }

        await using var db = Environment.CreateDbContext();
        Assert.False(await db.Campaigns.AnyAsync());
        Assert.False(await db.CampaignParticipants.AnyAsync());
        Assert.False(await db.CampaignSessions.AnyAsync());
    }

    [Fact]
    public async Task Create_OnDatedOneshotAndSessionSaveFailure_CommitsOnlyTheSuccessfulCampaignAndSession()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var gameId = await AddGameAsync();
        var created = await CreateAsync(owner, gameId, "Dated oneshot", true, StartDate);
        _save.BeforeSave = context => context.ChangeTracker.Entries<CampaignSession>()
            .Any(entry => entry.State == EntityState.Added)
            ? throw new InvalidOperationException("Injected session save failure.") : Task.CompletedTask;

        using var failed = await owner.PostAsJsonAsync(Route, new CreateCampaignRequest
        {
            Name = "Failed oneshot",
            GameId = gameId,
            IsOneshot = true,
        });
        await HttpAssert.ProblemAsync(failed, HttpStatusCode.InternalServerError);

        var page = await ReadSessionsAsync(owner, created.Id);
        var session = Assert.Single(page.Items);
        Assert.Equal(StartDate, session.Date);
        Assert.Equal(created.CreatorUserId, session.MasterUserId);
        Assert.Equal("Planned", session.Status);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(created.Id, await db.Campaigns.Select(item => item.Id).SingleAsync());
        Assert.Equal(session.Id, await db.CampaignSessions.Select(item => item.Id).SingleAsync());
        Assert.False(await db.Notifications.AnyAsync());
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
        var initialInstant = _clock.Now;
        var initialSessions = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        if (alreadyEnded)
        {
            _clock.Now = initialInstant.AddDays(1);
            using var end = await UpdateStatusAsync(owner, campaign.Id, "Ended");
            end.EnsureSuccessStatusCode();
        }

        _clock.Now = initialInstant.AddDays(3);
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
        var sessions = (await ReadSessionsAsync(admin, campaign.Id)).Items;
        var past = Assert.Single(sessions);
        Assert.Equal(initialSessions.Single(item => item.Date == StartDate).Id, past.Id);
        Assert.Equal((StartDate, creator.Id, "Held"), (past.Date, past.MasterUserId, past.Status));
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
                CampaignId = campaign.Id,
                UserId = member.Id,
                Periods =
                {
                    new CampaignParticipationPeriod
                    {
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
        using var response = await client.GetAsync($"{Route}/{263L}/history?{query}");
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
        _save.BeforeSave = context => context.ChangeTracker.Entries<Campaign>()
            .Any(item => item.Property(campaign => campaign.Status).IsModified) ? gate.EnterAsync() : Task.CompletedTask;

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

    [Fact]
    public async Task ChangeGroup_OnAuthorizedChanges_PreservesCreatorAndParticipationHistory()
    {
        var creator = await Environment.CreateActorAsync("User");
        var next = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var master = Environment.CreateBearerClient(await Environment.LoginAsync(next));
        using var removed = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var anonymous = Environment.CreateClient();
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Group changes", false);
        var route = $"{Route}/{campaign.Id}";
        await JoinAsync(campaign.Id, next.Id);
        await JoinAsync(campaign.Id, member.Id);
        await using (var arrange = Environment.CreateDbContext())
            await arrange.Campaigns.Where(item => item.Id == campaign.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, CampaignStatus.Paused));

        using var anonymousLeave = await anonymous.DeleteAsync($"{route}/participation");
        await HttpAssert.ProblemAsync(anonymousLeave, HttpStatusCode.Unauthorized);
        using var staffRemove = await staff.DeleteAsync($"{route}/participants/{member.Id}");
        await HttpAssert.ProblemAsync(staffRemove, HttpStatusCode.Forbidden);
        using var masterLeave = await owner.DeleteAsync($"{route}/participation");
        await HttpAssert.ProblemAsync(masterLeave, HttpStatusCode.Conflict);
        using var transfer = await TransferMasterAsync(owner, campaign.Id, next.Id);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);
        using var protectedCreator = await master.DeleteAsync($"{route}/participants/{creator.Id}");
        await HttpAssert.ProblemAsync(protectedCreator, HttpStatusCode.Conflict);
        using var protectedMaster = await owner.DeleteAsync($"{route}/participants/{next.Id}");
        await HttpAssert.ProblemAsync(protectedMaster, HttpStatusCode.Conflict);
        using var repeatedTransfer = await owner.PutAsJsonAsync($"{route}/master", new TransferCampaignMasterRequest { UserId = next.Id });
        await HttpAssert.ProblemAsync(repeatedTransfer, HttpStatusCode.Conflict);
        using var removal = await owner.DeleteAsync($"{route}/participants/{member.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removal.StatusCode);
        using var departure = await owner.DeleteAsync($"{route}/participation");
        Assert.Equal(HttpStatusCode.NoContent, departure.StatusCode);
        using var formerCreator = await TransferMasterAsync(owner, campaign.Id, creator.Id);
        await HttpAssert.ProblemAsync(formerCreator, HttpStatusCode.Forbidden);
        await JoinAsync(campaign.Id, creator.Id);
        using var restoredCreator = await TransferMasterAsync(owner, campaign.Id, creator.Id);
        Assert.Equal(HttpStatusCode.NoContent, restoredCreator.StatusCode);
        using var publicJoin = await master.PostAsync($"{route}/participants", null);
        Assert.Equal(HttpStatusCode.NotFound, publicJoin.StatusCode);

        var current = Assert.Single((await owner.GetFromJsonAsync<PagedResponse<CampaignResponse>>($"{Route}?id={campaign.Id}"))!.Items);
        Assert.Equal((creator.Id, creator.Id, "Paused"), (current.CreatorUserId, current.MasterUserId, current.Status));
        Assert.Equal(new[] { creator.Id, next.Id }.Order(), current.UserIds.Order());
        var history = (await ReadHistoryAsync(owner, campaign.Id)).Items;
        var transfers = history.Where(item => item.Kind == "CampaignMasterChanged").ToArray();
        Assert.Equal(2, transfers.Length);
        Assert.All(transfers, item => Assert.Equal((creator.Id, StartDate, _clock.Now.UtcDateTime, "ManualTransfer"),
            (item.ActorUserId, item.EffectiveOn, item.RecordedAt, item.Context.Cause)));
        Assert.DoesNotContain(history, item => item.Kind == "CampaignMasterAssignmentEnded");
        Assert.Single(history, item => item.Kind == "CampaignParticipationEnded" && item.Context.Cause == "VoluntaryDeparture");
        Assert.Single(history, item => item.Kind == "CampaignParticipationEnded" && item.Context.Cause == "Removal");

        await using var db = Environment.CreateDbContext();
        var founder = await db.CampaignParticipants.AsNoTracking().Include(item => item.Periods)
            .SingleAsync(item => item.CampaignId == campaign.Id && item.UserId == creator.Id);
        Assert.Equal(2, founder.Periods.Count);
        Assert.Equal(CampaignHistoryCause.InvitationAccepted, Assert.Single(founder.Periods, period => period.EndedAt == null).StartCause);
        var notices = await db.Notifications.AsNoTracking().Where(item => item.CampaignId == campaign.Id).ToListAsync();
        Assert.Equal(6, notices.Count);
        Assert.DoesNotContain(notices, item => item.RecipientId == creator.Id);
        var removalNotices = notices.Where(item => item.Kind == NotificationKind.CampaignParticipantRemoved).ToArray();
        Assert.Equal(new[] { member.Id, next.Id }.Order(), removalNotices.Select(item => item.RecipientId).Order());
        Assert.All(removalNotices, item => Assert.Equal((creator.Id, member.Id), (item.ActorUserId, item.ParticipantUserId)));
        var left = Assert.Single(notices, item => item.Kind == NotificationKind.CampaignParticipantLeft);
        Assert.Equal((creator.Id, next.Id), (left.ActorUserId, left.RecipientId));
        var inbox = await removed.GetFromJsonAsync<PagedResponse<NotificationResponse>>("/api/notifications");
        var received = Assert.Single(inbox!.Items, item => item.Kind == "CampaignParticipantRemoved");
        Assert.Equal((campaign.Id, creator.Id, member.Id),
            (received.Context.CampaignId!.Value, received.Context.ActorUserId, received.Context.ParticipantUserId));
        Assert.Equal(creator.UserName, received.Actor?.UserName);
        Assert.Equal(member.UserName, received.Participant?.UserName);
        Assert.Equal(campaign.Name, received.CampaignName);
    }

    [Fact]
    public async Task UpdateStatus_OnAllowedTransitions_PreservesTheGroupAndRecordsEachChangeOnce()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var master = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Campaign status", false);
        await JoinAsync(campaign.Id, member.Id);
        using var transfer = await TransferMasterAsync(owner, campaign.Id, member.Id);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);

        (HttpClient Actor, long ActorId, string Status, string Kind, string PreviousStatus)[] transitions =
        [
            (owner, creator.Id, "Paused", "CampaignPaused", "Ongoing"),
            (master, member.Id, "Ongoing", "CampaignResumed", "Paused"),
            (master, member.Id, "Paused", "CampaignPaused", "Ongoing"),
            (owner, creator.Id, "Ended", "CampaignCompleted", "Paused"),
            (master, member.Id, "Ongoing", "CampaignReactivated", "Ended"),
            (master, member.Id, "Ended", "CampaignCompleted", "Ongoing"),
        ];
        var recorded = new List<DateTime>();
        foreach (var (actor, _, status, _, _) in transitions)
        {
            _clock.Now = _clock.Now.AddMinutes(1);
            recorded.Add(_clock.Now.UtcDateTime);
            using var response = await UpdateStatusAsync(actor, campaign.Id, status);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var updated = Assert.IsType<CampaignResponse>(await response.Content.ReadFromJsonAsync<CampaignResponse>());
            Assert.Equal((campaign.Id, campaign.Name, campaign.GameId, status, creator.Id, member.Id),
                (updated.Id, updated.Name, updated.GameId, updated.Status, updated.CreatorUserId, updated.MasterUserId));
            Assert.Equal(new[] { creator.Id, member.Id }.Order(), updated.UserIds.Order());
        }

        using var repeat = await UpdateStatusAsync(master, campaign.Id, "Ended");
        await HttpAssert.ProblemAsync(repeat, HttpStatusCode.BadRequest);
        using var invalidTransition = await UpdateStatusAsync(owner, campaign.Id, "Paused");
        await HttpAssert.ProblemAsync(invalidTransition, HttpStatusCode.Conflict);

        var history = await ReadHistoryAsync(owner, campaign.Id);
        Assert.Equal(11, history.TotalCount);
        Assert.Equal(transitions.Select((change, index) => (change.Kind, change.ActorId, (string?)change.PreviousStatus,
                (string?)change.Status, StartDate, recorded[index])).Reverse(),
            history.Items.Take(transitions.Length).Select(item => (item.Kind, item.ActorUserId,
                item.Context.PreviousStatus, item.Context.NewStatus, item.EffectiveOn, item.RecordedAt)));
        Assert.All(history.Items.Where(item => item.Kind == "CampaignCompleted"),
            item => Assert.Equal("ManualCompletion", item.Context.Cause));

        await using var db = Environment.CreateDbContext();
        Assert.Equal(CampaignStatus.Ended, await db.Campaigns.Select(item => item.Status).SingleAsync());
        Assert.Equal(2, await db.CampaignParticipationPeriods.CountAsync(period => period.EndedAt == null));
        Assert.Equal(member.Id, await db.CampaignMasterAssignments.Where(item => item.EndedAt == null)
            .Select(item => item.UserId).SingleAsync());
        Assert.Equal(5, await db.CampaignLifecycleChanges.CountAsync());
        Assert.Equal(2, await db.CampaignCompletions.CountAsync());
        var notices = await db.Notifications.Where(item => item.Kind != NotificationKind.CampaignMasterChanged).ToListAsync();
        Assert.Equal(2, notices.Count);
        Assert.All(notices, item =>
        {
            Assert.Equal(NotificationKind.CampaignCompleted, item.Kind);
            Assert.Equal(campaign.Id, item.CampaignId);
        });
        Assert.Contains(notices, item => item.RecipientId == member.Id && item.ActorUserId == creator.Id);
        Assert.Contains(notices, item => item.RecipientId == creator.Id && item.ActorUserId == member.Id);
    }

    [Fact]
    public async Task UpdateStatus_OnUnauthorizedOrInvalidRequest_LeavesStateUnchanged()
    {
        var staffMember = await Environment.CreateActorAsync("Moderator");
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var staff = Environment.CreateBearerClient(await Environment.LoginAsync(staffMember));
        using var anonymous = Environment.CreateClient();
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Status permissions", false);
        await JoinAsync(campaign.Id, staffMember.Id);
        _save.BeforeSave = _ => throw new InvalidOperationException("Rejected status requests must not write.");

        using var unauthenticated = await UpdateStatusAsync(anonymous, campaign.Id, "Paused");
        using var unauthorized = await UpdateStatusAsync(staff, campaign.Id, "Ended");
        using var unauthorizedRepeat = await UpdateStatusAsync(staff, campaign.Id, "Ongoing");
        using var missing = await UpdateStatusAsync(owner, 264L, "Paused");
        using var invalid = await UpdateStatusAsync(owner, campaign.Id, "paused");
        using var repeat = await UpdateStatusAsync(owner, campaign.Id, "Ongoing");
        await HttpAssert.ProblemAsync(unauthenticated, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(unauthorized, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(unauthorizedRepeat, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(missing, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(repeat, HttpStatusCode.BadRequest);

        await using var db = Environment.CreateDbContext();
        Assert.Equal(CampaignStatus.Ongoing, await db.Campaigns.Select(item => item.Status).SingleAsync());
        Assert.Equal(CampaignLifecycleChangeKind.Created, await db.CampaignLifecycleChanges.Select(item => item.Kind).SingleAsync());
        Assert.False(await db.CampaignCompletions.AnyAsync());
        Assert.False(await db.Notifications.AnyAsync());
    }

    [Fact]
    public async Task UpdateStatus_OnLateNotificationFailure_RollsBackCompletion()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Completion rollback", true);
        await JoinAsync(campaign.Id, (await Environment.CreateActorAsync("User")).Id);
        await JoinAsync(campaign.Id, (await Environment.CreateActorAsync("User")).Id);
        var attempts = 0;
        _save.BeforeSave = context =>
        {
            if (context.ChangeTracker.Entries<Notification>().Any(entry => entry.State == EntityState.Added
                    && entry.Entity.Kind == NotificationKind.CampaignCompleted) && ++attempts == 2)
                throw new InvalidOperationException("Injected completion notification failure.");
            return Task.CompletedTask;
        };

        using var response = await UpdateStatusAsync(owner, campaign.Id, "Ended");
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);

        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, attempts);
        Assert.Equal(CampaignStatus.Ongoing, await db.Campaigns.Select(item => item.Status).SingleAsync());
        Assert.False(await db.CampaignCompletions.AnyAsync());
        Assert.False(await db.Notifications.AnyAsync());
    }

    [Fact]
    public async Task AssignSessionDate_OnAuthorizedFirstDateAndRepeat_KeepsTheIdAndNotifiesOnce()
    {
        var creator = await Environment.CreateActorAsync("User");
        var next = await Environment.CreateActorAsync("User");
        var moderator = await Environment.CreateActorAsync("Moderator");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var master = Environment.CreateBearerClient(await Environment.LoginAsync(next));
        using var staff = Environment.CreateBearerClient(await Environment.LoginAsync(moderator));
        using var anonymous = Environment.CreateClient();
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Undated oneshot", true);
        await JoinAsync(campaign.Id, next.Id);
        await JoinAsync(campaign.Id, moderator.Id);
        using var transfer = await TransferMasterAsync(owner, campaign.Id, next.Id);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);
        var session = Assert.Single((await ReadSessionsAsync(owner, campaign.Id)).Items);
        var path = $"{Route}/{campaign.Id}/sessions/{session.Id}/date";
        _clock.Now = _clock.Now.AddDays(1);

        using var unauthenticated = await AssignSessionDateAsync(anonymous, path, StartDate);
        using var unauthorized = await AssignSessionDateAsync(staff, path, StartDate);
        using var missing = await AssignSessionDateAsync(owner, $"{Route}/{campaign.Id}/sessions/{265L}/date", StartDate);
        using var early = await AssignSessionDateAsync(owner, path, StartDate.AddDays(-1));
        using var absent = await AssignSessionDateAsync(owner, path, null);
        await HttpAssert.ProblemAsync(unauthenticated, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(unauthorized, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(missing, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(early, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(absent, HttpStatusCode.BadRequest);

        foreach (var status in new[] { "Paused", "Ended" })
        {
            using var change = await UpdateStatusAsync(owner, campaign.Id, status);
            Assert.Equal(HttpStatusCode.OK, change.StatusCode);
            using var rejected = await AssignSessionDateAsync(owner, path, StartDate);
            await HttpAssert.ProblemAsync(rejected, HttpStatusCode.Conflict);
        }

        using var reactivate = await UpdateStatusAsync(owner, campaign.Id, "Ongoing");
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        using var assigned = await AssignSessionDateAsync(master, path, StartDate);
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var dated = Assert.IsType<CampaignSessionResponse>(await assigned.Content.ReadFromJsonAsync<CampaignSessionResponse>());
        Assert.Equal((session.Id, (DateOnly?)StartDate, next.Id, "Held"),
            (dated.Id, dated.Date, dated.MasterUserId, dated.Status));
        _save.BeforeSave = _ => throw new InvalidOperationException("Date repeats must not write.");
        using var repeat = await AssignSessionDateAsync(owner, path, StartDate);
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        var repeated = Assert.IsType<CampaignSessionResponse>(await repeat.Content.ReadFromJsonAsync<CampaignSessionResponse>());
        Assert.Equal((dated.Id, dated.Status), (repeated.Id, repeated.Status));
        using var changeDate = await AssignSessionDateAsync(owner, path, StartDate.AddDays(1));
        await HttpAssert.ProblemAsync(changeDate, HttpStatusCode.BadRequest);

        var page = await ReadSessionsAsync(owner, campaign.Id, "?status=Held");
        Assert.Equal(1, page.TotalCount);
        Assert.Equal(session.Id, Assert.Single(page.Items).Id);
        await using var db = Environment.CreateDbContext();
        var notices = await db.Notifications.Where(item => item.Kind == NotificationKind.SessionDateChanged).ToListAsync();
        Assert.Equal(new[] { creator.Id, moderator.Id }.Order(), notices.Select(item => item.RecipientId).Order());
        Assert.All(notices, item => Assert.Equal((next.Id, campaign.Id, session.Id),
            (item.ActorUserId, item.CampaignId, item.SessionId)));
    }

    [Fact]
    public async Task AssignSessionDate_OnLateNotificationFailure_RollsBackTheDateAndNotifications()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Date rollback", true);
        var session = Assert.Single((await ReadSessionsAsync(owner, campaign.Id)).Items);
        await JoinAsync(campaign.Id, (await Environment.CreateActorAsync("User")).Id);
        await JoinAsync(campaign.Id, (await Environment.CreateActorAsync("User")).Id);
        var attempts = 0;
        _save.BeforeSave = context => context.ChangeTracker.Entries<Notification>().Any(entry =>
            entry.State == EntityState.Added && entry.Entity.Kind == NotificationKind.SessionDateChanged)
            && ++attempts == 2 ? throw new InvalidOperationException("Injected notification failure.") : Task.CompletedTask;

        using var failed = await AssignSessionDateAsync(owner, $"{Route}/{campaign.Id}/sessions/{session.Id}/date", StartDate);
        await HttpAssert.ProblemAsync(failed, HttpStatusCode.InternalServerError);

        Assert.Equal(2, attempts);
        await using var db = Environment.CreateDbContext();
        var unchanged = await db.CampaignSessions.SingleAsync();
        Assert.Equal(session.Id, unchanged.Id);
        Assert.Null(unchanged.Date);
        Assert.False(await db.Notifications.AnyAsync());
    }

    [Fact]
    public async Task ConvertToRecurring_OnOngoingOneshot_KeepsRecordsAndNotifiesOnlyOtherActiveParticipants()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("Moderator");
        var former = await Environment.CreateActorAsync("User");
        var invitee = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var departed = Environment.CreateBearerClient(await Environment.LoginAsync(former));
        var today = StartDate.AddDays(7);
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Continuing group", true, today);
        var original = Assert.Single((await ReadSessionsAsync(owner, campaign.Id)).Items);
        await JoinAsync(campaign.Id, member.Id);
        await JoinAsync(campaign.Id, former.Id);
        var path = $"{Route}/{campaign.Id}";
        using var leave = await departed.DeleteAsync($"{path}/participation");
        Assert.Equal(HttpStatusCode.NoContent, leave.StatusCode);
        using var invitation = await SendInvitationAsync(owner, campaign.Id, invitee.Id);
        Assert.Equal(HttpStatusCode.Created, invitation.StatusCode);
        var character = await CreateCharacterAsync(participant, $"{path}/characters", "Amber");
        using var absence = await participant.PutAsync($"{path}/sessions/{original.Id}/absences/{member.Id}", null);
        Assert.Equal(HttpStatusCode.NoContent, absence.StatusCode);
        _clock.Now = _clock.Now.AddDays(7);

        using var invalid = await ConvertToRecurringAsync(owner, campaign.Id, ["Thursday", "Thursday"]);
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        using var forbidden = await ConvertToRecurringAsync(participant, campaign.Id, ["Thursday"]);
        await HttpAssert.ProblemAsync(forbidden, HttpStatusCode.Forbidden);
        using var response = await ConvertToRecurringAsync(owner, campaign.Id, ["Friday", "Thursday"]);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var converted = Assert.IsType<CampaignResponse>(await response.Content.ReadFromJsonAsync<CampaignResponse>());
        Assert.Equal((campaign.Id, creator.Id, (long?)creator.Id, "Ongoing", false),
            (converted.Id, converted.CreatorUserId, converted.MasterUserId, converted.Status, converted.IsOneshot));
        Assert.Equal(new[] { creator.Id, member.Id }, converted.UserIds);
        var schedule = Assert.IsType<CampaignScheduleResponse>(converted.Schedule);
        Assert.Equal(today, schedule.TrackingStartDate);
        Assert.Equal<string>(["Thursday", "Friday"], schedule.Weekdays);
        using var repeat = await ConvertToRecurringAsync(owner, campaign.Id, ["Saturday"]);
        await HttpAssert.ProblemAsync(repeat, HttpStatusCode.Conflict);

        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal<DateOnly?>([today.AddDays(7), today.AddDays(1), today], sessions.Select(session => session.Date));
        Assert.Equal(member.Id, Assert.Single(Assert.Single(sessions, session => session.Id == original.Id).AbsentUserIds));
        var history = (await ReadHistoryAsync(owner, campaign.Id)).Items;
        var change = Assert.Single(history, item => item.Kind == "CampaignModeChanged");
        Assert.Equal((creator.Id, today, _clock.Now.UtcDateTime, (bool?)true, (bool?)false),
            (change.ActorUserId, change.EffectiveOn, change.RecordedAt, change.Context.PreviousIsOneshot,
                change.Context.NewIsOneshot));
        Assert.Contains(history, item => item.Kind == "CampaignParticipationEnded" && item.Context.ParticipantUserId == former.Id);
        var inbox = await participant.GetFromJsonAsync<PagedResponse<NotificationResponse>>("/api/notifications");
        Assert.NotNull(inbox);
        var notice = Assert.Single(inbox.Items, item => item.Kind == "CampaignModeChanged");
        Assert.Equal((creator.Id, campaign.Id), (notice.Context.ActorUserId, notice.Context.CampaignId));
        await using var db = Environment.CreateDbContext();
        var savedNotice = Assert.Single(await db.Notifications.Where(item => item.Kind == NotificationKind.CampaignModeChanged)
            .AsNoTracking().ToListAsync());
        Assert.Equal(member.Id, savedNotice.RecipientId);
        Assert.False(await db.Notifications.AnyAsync(item => item.Kind == NotificationKind.CampaignDaysChanged));
        Assert.Equal(campaign.Id, await db.CampaignInvitations.Where(item => item.RecipientUserId == invitee.Id
            && item.Decision == null).Select(item => item.CampaignId).SingleAsync());
        Assert.Equal(character.Id, await db.CampaignCharacters.Select(item => item.Id).SingleAsync());
        Assert.Equal(creator.Id, await db.CampaignMasterAssignments.Select(item => item.UserId).SingleAsync());
        Assert.Equal(3, await db.CampaignParticipationPeriods.CountAsync());
    }

    [Fact]
    public async Task ConvertToRecurring_OnPausedUndatedOneshot_RemovesTheOriginalSessionAndDefersGeneration()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Paused oneshot", true);
        _clock.Now = _clock.Now.AddDays(1);
        using var pause = await UpdateStatusAsync(owner, campaign.Id, "Paused");
        Assert.Equal(HttpStatusCode.OK, pause.StatusCode);
        _clock.Now = _clock.Now.AddDays(2);

        using var response = await ConvertToRecurringAsync(owner, campaign.Id, ["Monday", "Wednesday"]);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var converted = Assert.IsType<CampaignResponse>(await response.Content.ReadFromJsonAsync<CampaignResponse>());
        Assert.False(converted.IsOneshot);
        Assert.Equal("Paused", converted.Status);
        Assert.Equal(StartDate.AddDays(3), converted.Schedule?.TrackingStartDate);
        await GenerateSessionsAsync();
        Assert.Empty((await ReadSessionsAsync(owner, campaign.Id)).Items);

        _clock.Now = _clock.Now.AddDays(3);
        using var resume = await UpdateStatusAsync(owner, campaign.Id, "Ongoing");
        Assert.Equal(HttpStatusCode.OK, resume.StatusCode);
        await GenerateSessionsAsync();

        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal<DateOnly?>([StartDate.AddDays(13), StartDate.AddDays(11), StartDate.AddDays(6)],
            sessions.Select(session => session.Date));
    }

    [Fact]
    public async Task ConvertToRecurring_OnEndedUndatedOneshot_RollsBackDeletionAndReactivationIfNotificationFails()
    {
        var member = await Environment.CreateActorAsync("User");
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var master = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Ended oneshot", true);
        var original = Assert.Single((await ReadSessionsAsync(owner, campaign.Id)).Items);
        await JoinAsync(campaign.Id, member.Id);
        await JoinAsync(campaign.Id, (await Environment.CreateActorAsync("User")).Id);
        using var transfer = await TransferMasterAsync(owner, campaign.Id, member.Id);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);
        using var complete = await UpdateStatusAsync(owner, campaign.Id, "Ended");
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        var initialCompletion = Assert.Single((await ReadHistoryAsync(owner, campaign.Id)).Items,
            item => item.Kind == "CampaignCompleted");
        _clock.Now = _clock.Now.AddDays(7);
        var attempts = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<Notification>().Any(entry => entry.State == EntityState.Added
            && entry.Entity.Kind == NotificationKind.CampaignModeChanged) && ++attempts == 2
            ? throw new InvalidOperationException("Injected conversion notification failure.") : Task.CompletedTask;

        using var failed = await ConvertToRecurringAsync(master, campaign.Id, ["Thursday"]);
        await HttpAssert.ProblemAsync(failed, HttpStatusCode.InternalServerError);
        Assert.Equal(2, attempts);
        await using (var db = Environment.CreateDbContext())
        {
            var unchanged = await db.Campaigns.AsNoTracking().SingleAsync();
            Assert.True(unchanged.IsOneshot);
            Assert.Equal(CampaignStatus.Ended, unchanged.Status);
            Assert.Null(unchanged.TrackingStartDate);
            Assert.Equal(original.Id, await db.CampaignSessions.Select(session => session.Id).SingleAsync());
            Assert.False(await db.CampaignScheduleRevisions.AnyAsync());
            Assert.False(await db.CampaignLifecycleChanges.AnyAsync(item => item.Kind == CampaignLifecycleChangeKind.ModeChanged
                || item.Kind == CampaignLifecycleChangeKind.Reactivated));
            Assert.False(await db.Notifications.AnyAsync(item => item.Kind == NotificationKind.CampaignModeChanged));
        }

        _save.BeforeSave = null;
        using var response = await ConvertToRecurringAsync(master, campaign.Id, ["Thursday"]);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var converted = Assert.IsType<CampaignResponse>(await response.Content.ReadFromJsonAsync<CampaignResponse>());
        Assert.False(converted.IsOneshot);
        Assert.Equal("Ongoing", converted.Status);
        var history = (await ReadHistoryAsync(owner, campaign.Id)).Items;
        var completion = Assert.Single(history, item => item.Kind == "CampaignCompleted");
        Assert.Equal((initialCompletion.ActorUserId, initialCompletion.EffectiveOn, initialCompletion.RecordedAt),
            (completion.ActorUserId, completion.EffectiveOn, completion.RecordedAt));
        var mode = Assert.Single(history, item => item.Kind == "CampaignModeChanged");
        var reactivation = Assert.Single(history, item => item.Kind == "CampaignReactivated");
        Assert.Equal((member.Id, StartDate.AddDays(7), _clock.Now.UtcDateTime),
            (reactivation.ActorUserId, reactivation.EffectiveOn, reactivation.RecordedAt));
        Assert.Equal((mode.ActorUserId, mode.EffectiveOn, mode.RecordedAt),
            (reactivation.ActorUserId, reactivation.EffectiveOn, reactivation.RecordedAt));
        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal<DateOnly?>([StartDate.AddDays(21), StartDate.AddDays(14), StartDate.AddDays(7)],
            sessions.Select(session => session.Date));
        Assert.DoesNotContain(sessions, session => session.Id == original.Id);
        await using var saved = Environment.CreateDbContext();
        Assert.Equal(2, await saved.Notifications.CountAsync(item => item.Kind == NotificationKind.CampaignModeChanged));
        Assert.Equal(2, await saved.Notifications.CountAsync(item => item.Kind == NotificationKind.CampaignCompleted));
    }

    [Fact]
    public async Task ConvertToRecurring_OnConcurrentRequests_CommitsOneModeChangeAndReserve()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Concurrent conversions", true);
        await JoinAsync(campaign.Id, (await Environment.CreateActorAsync("User")).Id);
        var gate = new AsyncGate(2);
        _save.BeforeSave = context => context.ChangeTracker.Entries<User>()
            .Any(entry => entry.Property(item => item.ConcurrencyStamp).IsModified) ? gate.EnterAsync() : Task.CompletedTask;

        var attempts = new[]
        {
            ConvertToRecurringAsync(owner, campaign.Id, ["Thursday"]),
            ConvertToRecurringAsync(owner, campaign.Id, ["Friday"]),
        };
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        var responses = await Task.WhenAll(attempts);
        using var success = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        using var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(conflict, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(1, await db.CampaignLifecycleChanges.CountAsync(item => item.Kind == CampaignLifecycleChangeKind.ModeChanged));
        Assert.Equal(1, await db.CampaignScheduleRevisions.CountAsync());
        Assert.Equal(3, await db.CampaignSessions.CountAsync());
        Assert.Equal(1, await db.Notifications.CountAsync(item => item.Kind == NotificationKind.CampaignModeChanged));
    }

    [Fact]
    public async Task UpdateSchedule_OnLegacyCampaignAndReserveFailure_LeavesItUnconfiguredUntilSuccessfulSetup()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Legacy campaign", false);
        await using (var db = Environment.CreateDbContext())
        {
            (await db.Campaigns.SingleAsync(item => item.Id == campaign.Id)).TrackingStartDate = null;
            db.CampaignSessions.RemoveRange(await db.CampaignSessions.ToListAsync());
            db.CampaignScheduleRevisions.RemoveRange(await db.CampaignScheduleRevisions.ToListAsync());
            await db.SaveChangesAsync();
        }
        _clock.Now = _clock.Now.AddDays(9);
        using var tooEarly = await UpdateScheduleAsync(owner, campaign.Id, ["Thursday"], StartDate.AddDays(-1));
        await HttpAssert.ProblemAsync(tooEarly, HttpStatusCode.BadRequest);
        _save.BeforeSave = db => db.ChangeTracker.Entries<CampaignSession>().Any(entry => entry.State == EntityState.Added)
            ? throw new InvalidOperationException("Injected initial reserve failure.") : Task.CompletedTask;
        using var failure = await UpdateScheduleAsync(owner, campaign.Id, ["Thursday"], StartDate);
        await HttpAssert.ProblemAsync(failure, HttpStatusCode.InternalServerError);
        await using (var db = Environment.CreateDbContext())
        {
            Assert.Null(await db.Campaigns.Select(item => item.TrackingStartDate).SingleAsync());
            Assert.False(await db.CampaignScheduleRevisions.AnyAsync());
            Assert.False(await db.CampaignSessions.AnyAsync());
        }

        _save.BeforeSave = null;
        using var setup = await UpdateScheduleAsync(owner, campaign.Id, ["Thursday"], StartDate);
        setup.EnsureSuccessStatusCode();
        var reserve = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal<DateOnly?>([StartDate.AddDays(28), StartDate.AddDays(21), StartDate.AddDays(14)], reserve.Select(item => item.Date));
        await GenerateSessionsAsync();
        var held = (await ReadSessionsAsync(owner, campaign.Id, "?status=Held")).Items;
        Assert.Equal<DateOnly?>([StartDate.AddDays(7), StartDate], held.Select(item => item.Date));
    }

    [Fact]
    public async Task UpdateSchedule_OnCollisionAndLateFailure_PreservesSessionIdentityAndRollsBackNotices()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Weekday edit", false,
            schedule: new UpdateCampaignScheduleRequest { Weekdays = ["Friday", "Thursday"] });
        await JoinAsync(campaign.Id, member.Id);
        await JoinAsync(campaign.Id, other.Id);
        var before = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        var stable = before.Single(item => item.Date == StartDate);
        var automatic = before.Single(item => item.Date == StartDate.AddDays(1));
        var pinned = before.Single(item => item.Date == StartDate.AddDays(7));
        var sessionPath = $"{Route}/{campaign.Id}/sessions/{automatic.Id}";
        using var mark = await participant.PutAsync($"{sessionPath}/absences/{member.Id}", null);
        Assert.Equal(HttpStatusCode.NoContent, mark.StatusCode);
        using var pin = await AssignSessionDateAsync(participant, $"{Route}/{campaign.Id}/sessions/{pinned.Id}/date", StartDate.AddDays(2));
        pin.EnsureSuccessStatusCode();
        using var forbidden = await UpdateScheduleAsync(participant, campaign.Id, ["Saturday", "Thursday"]);
        await HttpAssert.ProblemAsync(forbidden, HttpStatusCode.Forbidden);

        var noticeAttempts = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<Notification>().Any(entry => entry.State == EntityState.Added
            && entry.Entity.Kind == NotificationKind.CampaignDaysChanged) && ++noticeAttempts == 2
            ? throw new InvalidOperationException("Injected weekday notification failure.") : Task.CompletedTask;
        using var failed = await UpdateScheduleAsync(owner, campaign.Id, ["Saturday", "Thursday"]);
        await HttpAssert.ProblemAsync(failed, HttpStatusCode.InternalServerError);
        Assert.Equal(2, noticeAttempts);
        await using (var db = Environment.CreateDbContext())
        {
            Assert.Equal(1, await db.CampaignScheduleRevisions.CountAsync());
            Assert.False(await db.Notifications.AnyAsync(item => item.Kind == NotificationKind.CampaignDaysChanged));
            Assert.Equal(automatic.Date, await db.CampaignSessions.Where(item => item.Id == automatic.Id)
                .Select(item => item.Date).SingleAsync());
        }

        _save.BeforeSave = null;
        using var edit = await UpdateScheduleAsync(owner, campaign.Id, ["Saturday", "Thursday"]);
        edit.EnsureSuccessStatusCode();
        var result = Assert.IsType<CampaignResponse>(await edit.Content.ReadFromJsonAsync<CampaignResponse>());
        Assert.Equal<string>(["Thursday", "Saturday"], result.Schedule!.Weekdays);
        var updated = (await ReadSessionsAsync(participant, campaign.Id)).Items;
        Assert.Equal(StartDate, updated.Single(item => item.Id == stable.Id).Date);
        Assert.Equal(StartDate.AddDays(2), updated.Single(item => item.Id == pinned.Id).Date);
        var moved = updated.Single(item => item.Id == automatic.Id);
        Assert.Equal(StartDate.AddDays(9), moved.Date);
        Assert.Equal(member.Id, Assert.Single(moved.AbsentUserIds));
        await using var stored = Environment.CreateDbContext();
        var notices = await stored.Notifications.Where(item => item.Kind == NotificationKind.CampaignDaysChanged).ToListAsync();
        Assert.Equal(new[] { member.Id, other.Id }.Order(), notices.Select(item => item.RecipientId).Order());
        Assert.All(notices, item => Assert.Equal((creator.Id, campaign.Id, (long?)null),
            (item.ActorUserId, item.CampaignId, item.SessionId)));
        Assert.Equal(2, await stored.Notifications.CountAsync(item => item.Kind == NotificationKind.SessionDateChanged));
    }

    [Fact]
    public async Task SetSessionAbsence_OnPastParticipationBoundaries_CorrectsOnlyTheSelectedAccount()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Attendance", false,
            schedule: new UpdateCampaignScheduleRequest { Weekdays = ["Thursday", "Friday", "Saturday"] });
        _clock.Now = _clock.Now.AddDays(1);
        await JoinAsync(campaign.Id, member.Id);
        using var leave = await participant.DeleteAsync($"{Route}/{campaign.Id}/participation");
        Assert.Equal(HttpStatusCode.NoContent, leave.StatusCode);
        _clock.Now = _clock.Now.AddDays(2);
        await JoinAsync(campaign.Id, member.Id);

        using var publicReader = await Environment.CreateAuthenticatedClientAsync("User");
        var sessions = (await ReadSessionsAsync(publicReader, campaign.Id, "?status=Held")).Items.OrderBy(item => item.Date).ToArray();
        Assert.Equal(creator.Id, Assert.Single(sessions[0].AttendedUserIds));
        Assert.Equal<long>([creator.Id, member.Id], sessions[1].AttendedUserIds);
        Assert.Equal(creator.Id, Assert.Single(sessions[2].AttendedUserIds));
        using var invalid = await owner.PutAsync($"{Route}/{campaign.Id}/sessions/{sessions[1].Id}/absences/0", null);
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        using var gap = await owner.PutAsync($"{Route}/{campaign.Id}/sessions/{sessions[2].Id}/absences/{member.Id}", null);
        await HttpAssert.ProblemAsync(gap, HttpStatusCode.Conflict);

        var marker = $"{Route}/{campaign.Id}/sessions/{sessions[1].Id}/absences/{member.Id}";
        using var denied = await publicReader.PutAsync(marker, null);
        await HttpAssert.ProblemAsync(denied, HttpStatusCode.Forbidden);
        using var pause = await UpdateStatusAsync(owner, campaign.Id, "Paused");
        pause.EnsureSuccessStatusCode();
        using var mark = await owner.PutAsync(marker, null);
        Assert.Equal(HttpStatusCode.NoContent, mark.StatusCode);
        var corrected = (await ReadSessionsAsync(publicReader, campaign.Id)).Items.Single(item => item.Id == sessions[1].Id);
        Assert.Equal(creator.Id, Assert.Single(corrected.AttendedUserIds));
        Assert.Equal(member.Id, Assert.Single(corrected.AbsentUserIds));
        using var clear = await owner.DeleteAsync(marker);
        Assert.Equal(HttpStatusCode.NoContent, clear.StatusCode);
        var restored = (await ReadSessionsAsync(publicReader, campaign.Id)).Items.Single(item => item.Id == sessions[1].Id);
        Assert.Equal<long>([creator.Id, member.Id], restored.AttendedUserIds);
        Assert.Empty(restored.AbsentUserIds);
    }

    [Fact]
    public async Task QuerySessions_OnConcurrentAbsence_ReturnsConsistentAttendance()
    {
        var creator = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Concurrent attendance", false);
        _clock.Now = _clock.Now.AddDays(1);
        var session = Assert.Single((await ReadSessionsAsync(reader, campaign.Id, "?status=Held")).Items);
        var gate = new AsyncGate();
        _query.BeforeRead = sql => sql.Contains("\"CampaignSessions\"", StringComparison.Ordinal)
            && sql.Contains("INNER JOIN \"CampaignParticipants\"", StringComparison.Ordinal)
            && sql.Contains("\"CampaignSessionAbsences\"", StringComparison.Ordinal)
                ? gate.EnterAsync() : Task.CompletedTask;

        var pending = ReadSessionsAsync(reader, campaign.Id, "?status=Held");
        try
        {
            await gate.Arrived;
            using var marked = await owner.PutAsync($"{Route}/{campaign.Id}/sessions/{session.Id}/absences/{creator.Id}", null);
            Assert.Equal(HttpStatusCode.NoContent, marked.StatusCode);
        }
        finally
        {
            gate.Release();
        }

        var corrected = Assert.Single((await pending).Items);
        Assert.Empty(corrected.AttendedUserIds);
        Assert.Equal(creator.Id, Assert.Single(corrected.AbsentUserIds));
    }

    [Fact]
    public async Task AssignSessionDate_OnConcurrentDeletionOfSameDateSession_ReturnsNotFound()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Concurrent session deletion", false);
        _clock.Now = _clock.Now.AddDays(1);
        var session = Assert.Single((await ReadSessionsAsync(owner, campaign.Id, "?status=Held")).Items);
        var path = $"{Route}/{campaign.Id}/sessions/{session.Id}";
        var gate = new AsyncGate();
        _query.BeforeRead = sql => sql.Contains("\"CampaignSessions\"", StringComparison.Ordinal)
            && sql.Contains("\"CampaignMasterAssignments\"", StringComparison.Ordinal)
                ? gate.EnterAsync() : Task.CompletedTask;

        var pending = AssignSessionDateAsync(owner, $"{path}/date", StartDate);
        try
        {
            await gate.Arrived;
            using var deleted = await owner.DeleteAsync(path);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }
        finally
        {
            gate.Release();
        }

        using var result = await pending;
        await HttpAssert.ProblemAsync(result, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AssignSessionDate_OnPausedCampaignAndOccupiedOrPastDates_OnlyMovesTodayAndFutureSessions()
    {
        var member = await Environment.CreateActorAsync("User");
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Session move", false,
            schedule: new UpdateCampaignScheduleRequest { Weekdays = ["Thursday", "Friday", "Saturday"] });
        await JoinAsync(campaign.Id, member.Id);
        _clock.Now = _clock.Now.AddDays(1);
        using var pause = await UpdateStatusAsync(owner, campaign.Id, "Paused");
        pause.EnsureSuccessStatusCode();
        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items.OrderBy(item => item.Date).ToArray();
        var today = $"{Route}/{campaign.Id}/sessions/{sessions[1].Id}";
        var past = $"{Route}/{campaign.Id}/sessions/{sessions[0].Id}";
        using var movePast = await AssignSessionDateAsync(participant, $"{past}/date", StartDate.AddDays(3));
        using var moveToPast = await AssignSessionDateAsync(participant, $"{today}/date", StartDate);
        using var occupied = await AssignSessionDateAsync(participant, $"{today}/date", StartDate.AddDays(2));
        await HttpAssert.ProblemAsync(movePast, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(moveToPast, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(occupied, HttpStatusCode.Conflict);
        using var moved = await AssignSessionDateAsync(participant, $"{today}/date", StartDate.AddDays(3));
        moved.EnsureSuccessStatusCode();
        var changed = Assert.IsType<CampaignSessionResponse>(await moved.Content.ReadFromJsonAsync<CampaignSessionResponse>());
        Assert.Equal((sessions[1].Id, (DateOnly?)StartDate.AddDays(3)), (changed.Id, changed.Date));
        using var toToday = await AssignSessionDateAsync(participant, $"{today}/date", StartDate.AddDays(1));
        toToday.EnsureSuccessStatusCode();
        using var completed = await UpdateStatusAsync(owner, campaign.Id, "Ended");
        completed.EnsureSuccessStatusCode();
        using var rejected = await AssignSessionDateAsync(participant, $"{today}/date", StartDate.AddDays(4));
        await HttpAssert.ProblemAsync(rejected, HttpStatusCode.Conflict);
        var completedSessions = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal<long>([sessions[1].Id, sessions[0].Id], completedSessions.Select(item => item.Id));
    }

    [Fact]
    public async Task SetSessionCancellation_OnPausedCampaign_AppliesAccountingWithoutChangingDatesOrAbsences()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Cancelled meetings", false,
            schedule: new UpdateCampaignScheduleRequest { Weekdays = ["Thursday", "Friday", "Saturday"] });
        await JoinAsync(campaign.Id, member.Id);
        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items.OrderBy(item => item.Date).ToArray();
        var past = $"{Route}/{campaign.Id}/sessions/{sessions[0].Id}";
        var future = $"{Route}/{campaign.Id}/sessions/{sessions[2].Id}/cancellation";
        using var absence = await owner.PutAsync($"{past}/absences/{member.Id}", null);
        Assert.Equal(HttpStatusCode.NoContent, absence.StatusCode);
        _clock.Now = _clock.Now.AddDays(1);
        using var pause = await UpdateStatusAsync(owner, campaign.Id, "Paused");
        pause.EnsureSuccessStatusCode();

        using var cancel = await participant.PutAsync($"{past}/cancellation", null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var cancelled = Assert.IsType<CampaignSessionResponse>(await cancel.Content.ReadFromJsonAsync<CampaignSessionResponse>());
        Assert.Equal((sessions[0].Id, sessions[0].Date, "Cancelled", true),
            (cancelled.Id, cancelled.Date, cancelled.Status, cancelled.IsExplicitlyCancelled));
        Assert.Empty(cancelled.AttendedUserIds);
        Assert.Equal<long>([member.Id], cancelled.AbsentUserIds);
        using var repeat = await participant.PutAsync($"{past}/cancellation", null);
        await HttpAssert.ProblemAsync(repeat, HttpStatusCode.Conflict);
        using var undo = await owner.DeleteAsync($"{past}/cancellation");
        Assert.Equal(HttpStatusCode.OK, undo.StatusCode);
        var restored = Assert.IsType<CampaignSessionResponse>(await undo.Content.ReadFromJsonAsync<CampaignSessionResponse>());
        Assert.Equal((cancelled.Id, cancelled.Date, "Held", false),
            (restored.Id, restored.Date, restored.Status, restored.IsExplicitlyCancelled));
        Assert.Equal<long>([creator.Id], restored.AttendedUserIds);
        Assert.Equal<long>([member.Id], restored.AbsentUserIds);

        using var cancelFuture = await participant.PutAsync(future, null);
        Assert.Equal(HttpStatusCode.OK, cancelFuture.StatusCode);
        _clock.Now = _clock.Now.AddDays(2);
        var stillCancelled = Assert.Single((await ReadSessionsAsync(owner, campaign.Id, "?status=Cancelled")).Items);
        Assert.Equal(sessions[2].Id, stillCancelled.Id);
        Assert.True(stillCancelled.IsExplicitlyCancelled);
        using var undoFuture = await participant.DeleteAsync(future);
        Assert.Equal(HttpStatusCode.OK, undoFuture.StatusCode);
        var excluded = Assert.IsType<CampaignSessionResponse>(await undoFuture.Content.ReadFromJsonAsync<CampaignSessionResponse>());
        Assert.Equal((stillCancelled.Id, "Cancelled", false), (excluded.Id, excluded.Status, excluded.IsExplicitlyCancelled));
        Assert.Empty(excluded.AttendedUserIds);
        using var cancelExcluded = await participant.PutAsync(future, null);
        await HttpAssert.ProblemAsync(cancelExcluded, HttpStatusCode.Conflict);
        using var undoExcluded = await participant.DeleteAsync(future);
        await HttpAssert.ProblemAsync(undoExcluded, HttpStatusCode.Conflict);
        await using var stored = Environment.CreateDbContext();
        Assert.False(await stored.Notifications.AnyAsync());
    }

    [Fact]
    public async Task SetSessionCancellation_OnConvertedSessions_RequiresMembershipDateAndAllowedCampaign()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var outsider = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var anonymous = Environment.CreateClient();
        var game = await AddGameAsync();
        var dated = await CreateAsync(owner, game, "Dated oneshot", true, StartDate);
        var undated = await CreateAsync(owner, game, "Undated oneshot", true);
        var datedSession = Assert.Single((await ReadSessionsAsync(owner, dated.Id)).Items);
        var undatedSession = Assert.Single((await ReadSessionsAsync(owner, undated.Id)).Items);
        var path = $"{Route}/{dated.Id}/sessions/{datedSession.Id}/cancellation";
        var undatedPath = $"{Route}/{undated.Id}/sessions/{undatedSession.Id}/cancellation";
        using var unauthenticated = await anonymous.PutAsync(path, null);
        await HttpAssert.ProblemAsync(unauthenticated, HttpStatusCode.Unauthorized);
        using var unauthorized = await outsider.PutAsync(path, null);
        await HttpAssert.ProblemAsync(unauthorized, HttpStatusCode.Forbidden);
        using var oneshot = await owner.PutAsync(path, null);
        await HttpAssert.ProblemAsync(oneshot, HttpStatusCode.Conflict);
        using var convertDated = await ConvertToRecurringAsync(owner, dated.Id, ["Thursday"]);
        convertDated.EnsureSuccessStatusCode();
        using var convertUndated = await ConvertToRecurringAsync(owner, undated.Id, ["Thursday"]);
        convertUndated.EnsureSuccessStatusCode();
        using var removed = await owner.PutAsync(undatedPath, null);
        await HttpAssert.ProblemAsync(removed, HttpStatusCode.NotFound);
        using var wrongCampaign = await owner.DeleteAsync($"{Route}/{undated.Id}/sessions/{datedSession.Id}/cancellation");
        await HttpAssert.ProblemAsync(wrongCampaign, HttpStatusCode.NotFound);
        using var cancel = await owner.PutAsync(path, null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        using var end = await UpdateStatusAsync(owner, dated.Id, "Ended");
        end.EnsureSuccessStatusCode();
        using var ended = await owner.DeleteAsync(path);
        await HttpAssert.ProblemAsync(ended, HttpStatusCode.Conflict);
        var kept = Assert.Single((await ReadSessionsAsync(owner, dated.Id)).Items);
        Assert.Equal(datedSession.Id, kept.Id);
        Assert.True(kept.IsExplicitlyCancelled);
    }

    [Fact]
    public async Task SetSessionCancellation_OnSaveFailure_DoesNotCommitTheCancellation()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Cancellation rollback", false);
        var session = (await ReadSessionsAsync(owner, campaign.Id)).Items.Single(item => item.Date == StartDate);
        _save.BeforeSave = db => db.ChangeTracker.Entries<CampaignSession>().Any(entry => entry.Entity.Id == session.Id
            && entry.Property(item => item.IsNotHeld).IsModified)
            ? throw new InvalidOperationException("Injected cancellation failure.") : Task.CompletedTask;

        using var response = await owner.PutAsync($"{Route}/{campaign.Id}/sessions/{session.Id}/cancellation", null);
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);

        await using var stored = Environment.CreateDbContext();
        Assert.False((await stored.CampaignSessions.SingleAsync(item => item.Id == session.Id)).IsNotHeld);
    }

    [Fact]
    public async Task DeleteSession_OnCancelledPastOccurrence_RemovesItsBlockOnTrackingWithoutRegeneratingIt()
    {
        var member = await Environment.CreateActorAsync("User");
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Delete occurrence", false);
        await JoinAsync(campaign.Id, member.Id);
        var session = (await ReadSessionsAsync(owner, campaign.Id)).Items.Single(item => item.Date == StartDate);
        var path = $"{Route}/{campaign.Id}/sessions/{session.Id}";
        using var tooSoon = await owner.DeleteAsync(path);
        await HttpAssert.ProblemAsync(tooSoon, HttpStatusCode.Conflict);
        using var mark = await owner.PutAsync($"{path}/absences/{member.Id}", null);
        Assert.Equal(HttpStatusCode.NoContent, mark.StatusCode);
        await using (var db = Environment.CreateDbContext())
        {
            (await db.CampaignSessions.SingleAsync(item => item.Id == session.Id)).IsNotHeld = true;
            await db.SaveChangesAsync();
        }
        _clock.Now = _clock.Now.AddDays(1);
        using var blocked = await UpdateScheduleAsync(owner, campaign.Id, ["Thursday"], StartDate.AddDays(1));
        await HttpAssert.ProblemAsync(blocked, HttpStatusCode.Conflict);
        using var denied = await participant.DeleteAsync(path);
        await HttpAssert.ProblemAsync(denied, HttpStatusCode.Forbidden);
        using var delete = await owner.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        await GenerateSessionsAsync();
        using var permitted = await UpdateScheduleAsync(owner, campaign.Id, ["Thursday"], StartDate.AddDays(1));
        permitted.EnsureSuccessStatusCode();
        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal(3, sessions.Count);
        Assert.DoesNotContain(sessions, item => item.Id == session.Id || item.Date == StartDate);
        await using var stored = Environment.CreateDbContext();
        Assert.False(await stored.CampaignSessionAbsences.AnyAsync());
        Assert.Equal(StartDate, (await stored.CampaignSkippedOccurrences.SingleAsync()).ScheduledOn);
        Assert.False(await stored.Notifications.AnyAsync(item => item.Kind == NotificationKind.CampaignDaysChanged));
    }

    [Fact]
    public async Task GenerateSessions_OnDowntimeAndPause_UsesHistoricalWeekdaysAndReusesCurrentRecords()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Catch-up", false);
        var oneshot = await CreateAsync(owner, await AddGameAsync(), "One session", true);
        _clock.Now = _clock.Now.AddDays(28);
        using var weekdays = await UpdateScheduleAsync(owner, campaign.Id, ["Friday"]);
        weekdays.EnsureSuccessStatusCode();
        using var pause = await UpdateStatusAsync(owner, campaign.Id, "Paused");
        pause.EnsureSuccessStatusCode();
        _clock.Now = _clock.Now.AddDays(4);
        await GenerateSessionsAsync();
        Assert.Equal(3, (await ReadSessionsAsync(owner, campaign.Id)).TotalCount);
        using var resume = await UpdateStatusAsync(owner, campaign.Id, "Ongoing");
        resume.EnsureSuccessStatusCode();

        await GenerateSessionsAsync();
        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal<DateOnly?>([StartDate.AddDays(50), StartDate.AddDays(43), StartDate.AddDays(36),
            StartDate.AddDays(21), StartDate.AddDays(14), StartDate.AddDays(7), StartDate], sessions.Select(item => item.Date));
        Assert.Equal("Held", sessions.Single(item => item.Date == StartDate.AddDays(21)).Status);
        await GenerateSessionsAsync();
        Assert.Equal(sessions.Select(item => item.Id), (await ReadSessionsAsync(owner, campaign.Id)).Items.Select(item => item.Id));
        Assert.Single((await ReadSessionsAsync(owner, oneshot.Id)).Items);
    }

    [Fact]
    public async Task GenerateSessions_OnCancelledAndDistantSessions_CountsOnlyUncancelledDatesAndReusesDatesAfterCompletion()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Session reserve", false);
        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items.OrderBy(item => item.Date).ToArray();
        var distant = StartDate.AddDays(100);
        using var move = await AssignSessionDateAsync(owner, $"{Route}/{campaign.Id}/sessions/{sessions[2].Id}/date", distant);
        move.EnsureSuccessStatusCode();
        var cancellation = $"{Route}/{campaign.Id}/sessions/{sessions[1].Id}/cancellation";
        using var cancel = await owner.PutAsync(cancellation, null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        await GenerateSessionsAsync();
        var planned = (await ReadSessionsAsync(owner, campaign.Id, "?status=Planned")).Items;
        Assert.Equal<DateOnly?>([distant, StartDate.AddDays(21), StartDate], planned.Select(item => item.Date));
        Assert.Equal(sessions[1].Id, Assert.Single((await ReadSessionsAsync(owner, campaign.Id, "?status=Cancelled")).Items).Id);
        using var undo = await owner.DeleteAsync(cancellation);
        Assert.Equal(HttpStatusCode.OK, undo.StatusCode);
        var restored = Assert.IsType<CampaignSessionResponse>(await undo.Content.ReadFromJsonAsync<CampaignSessionResponse>());
        Assert.Equal((sessions[1].Id, "Planned", false), (restored.Id, restored.Status, restored.IsExplicitlyCancelled));
        await GenerateSessionsAsync();
        var surplus = (await ReadSessionsAsync(owner, campaign.Id, "?status=Planned")).Items;
        Assert.Equal<long>([planned[0].Id, planned[1].Id, restored.Id, planned[2].Id], surplus.Select(item => item.Id));
        using var cancelAgain = await owner.PutAsync(cancellation, null);
        Assert.Equal(HttpStatusCode.OK, cancelAgain.StatusCode);
        using var end = await UpdateStatusAsync(owner, campaign.Id, "Ended");
        end.EnsureSuccessStatusCode();
        Assert.Equal(sessions[0].Id, Assert.Single((await ReadSessionsAsync(owner, campaign.Id)).Items).Id);
        using var reactivate = await UpdateStatusAsync(owner, campaign.Id, "Ongoing");
        reactivate.EnsureSuccessStatusCode();
        await GenerateSessionsAsync();
        var scheduled = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal<DateOnly?>([StartDate.AddDays(14), StartDate.AddDays(7), StartDate], scheduled.Select(item => item.Date));
        Assert.DoesNotContain(scheduled, item => item.Id == sessions[1].Id || item.Id == sessions[2].Id);
    }

    [Fact]
    public async Task GenerateSessions_OnConcurrentWeekdayEdit_DoesNotCommitStaleOccurrences()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Concurrent generation", false);
        _clock.Now = _clock.Now.AddDays(1);
        var gate = new AsyncGate();
        var waits = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<Campaign>().Any(entry => entry.Entity.Id == campaign.Id
            && entry.Property(item => item.Status).IsModified) && Interlocked.Increment(ref waits) == 1
            ? gate.EnterAsync() : Task.CompletedTask;

        var pending = GenerateSessionsAsync();
        try
        {
            await gate.Arrived;
            using var edited = await UpdateScheduleAsync(owner, campaign.Id, ["Friday"]);
            edited.EnsureSuccessStatusCode();
        }
        finally
        {
            gate.Release();
        }
        await pending;
        _save.BeforeSave = null;
        await GenerateSessionsAsync();
        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal<DateOnly?>([StartDate.AddDays(15), StartDate.AddDays(8), StartDate.AddDays(1), StartDate],
            sessions.Select(item => item.Date));
    }

    [Fact]
    public async Task GenerateSessions_OnWeekdayEditAfterCapturedDate_SkipsCampaignUntilNextRun()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Midnight generation", false);
        _clock.Now = new DateTimeOffset(2026, 1, 23, 4, 59, 0, TimeSpan.Zero);
        var gate = new AsyncGate();
        var reads = 0;
        _query.BeforeRead = sql => sql.Contains("\"TrackingStartDate\" IS NOT NULL", StringComparison.Ordinal)
            && sql.Contains("ORDER BY", StringComparison.Ordinal) && Interlocked.Increment(ref reads) == 1
                ? gate.EnterAsync() : Task.CompletedTask;

        var pending = GenerateSessionsAsync();
        try
        {
            await gate.Arrived;
            _clock.Now = _clock.Now.AddMinutes(1);
            using var edited = await UpdateScheduleAsync(owner, campaign.Id, ["Friday"]);
            edited.EnsureSuccessStatusCode();
        }
        finally
        {
            gate.Release();
        }

        await pending;
        Assert.Equal(3, (await ReadSessionsAsync(owner, campaign.Id)).TotalCount);
        await GenerateSessionsAsync();
        var sessions = (await ReadSessionsAsync(owner, campaign.Id)).Items;
        Assert.Equal<DateOnly?>([StartDate.AddDays(36), StartDate.AddDays(29), StartDate.AddDays(22),
            StartDate.AddDays(21), StartDate.AddDays(14), StartDate.AddDays(7), StartDate], sessions.Select(item => item.Date));
    }

    [Fact]
    public async Task QuerySessions_OnLifecycleAndDateBoundaries_FiltersAndPagesByComputedStatus()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Recurring sessions", false,
            schedule: new UpdateCampaignScheduleRequest { Weekdays = ["Thursday"], TrackingStartDate = StartDate.AddDays(30) });
        await JoinAsync(campaign.Id, (await Environment.CreateActorAsync("User")).Id);
        var initialInstant = _clock.Now;
        var rolledBack = Assert.Single(await RecordSessionsAsync(campaign.Id, [StartDate], commit: false));
        var ids = new long[15];
        (await RecordSessionsAsync(campaign.Id, Enumerable.Range(0, 6).Select(StartDate.AddDays))).CopyTo(ids, 0);

        (int Day, string Status, int HeldTotal)[] changes =
        [
            (1, "Paused", 1), (3, "Ongoing", 2), (4, "Paused", 3), (5, "Ended", 4),
            (7, "Ongoing", 4), (8, "Ended", 5), (10, "Ongoing", 6),
        ];
        foreach (var (day, status, heldTotal) in changes)
        {
            _clock.Now = initialInstant.AddDays(day);
            using var result = await UpdateStatusAsync(owner, campaign.Id, status);
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            if (day is 7 or 10)
            {
                var from = day - 1;
                var through = day == 7 ? 8 : 14;
                (await RecordSessionsAsync(campaign.Id, Enumerable.Range(from, through - from + 1).Select(StartDate.AddDays)))
                    .CopyTo(ids, from);
            }
            Assert.Equal(heldTotal, (await ReadSessionsAsync(owner, campaign.Id, "?status=Held&pageSize=1")).TotalCount);
        }

        await using (var db = Environment.CreateDbContext())
        {
            var notHeld = await db.CampaignSessions.Where(item => item.Id == ids[11] || item.Id == ids[14]).ToListAsync();
            foreach (var session in notHeld)
                session.IsNotHeld = true;
            await db.SaveChangesAsync();
        }
        _clock.Now = initialInstant.AddDays(12);
        var all = await ReadSessionsAsync(owner, campaign.Id);
        Assert.Equal(ids.Length, all.TotalCount);
        Assert.DoesNotContain(all.Items, item => item.Id == rolledBack);
        Assert.Equal(ids.Reverse(), all.Items.Select(item => item.Id));
        var upcoming = await ReadSessionsAsync(owner, campaign.Id, "?period=Upcoming");
        Assert.Equal(ids[12..], upcoming.Items.Select(item => item.Id));
        var past = await ReadSessionsAsync(owner, campaign.Id, "?period=Past&pageSize=2");
        Assert.Equal(12, past.TotalCount);
        Assert.Equal(ids[..2], past.Items.Select(item => item.Id));
        var cancelled = await ReadSessionsAsync(owner, campaign.Id, "?period=Past&status=Cancelled");
        Assert.Equal([ids[2], ids[5], ids[6], ids[9], ids[11]], cancelled.Items.Select(item => item.Id));
        (string Status, int[] Days)[] expected =
        [
            ("Held", [10, 8, 7, 4, 3, 1, 0]),
            ("Planned", [13, 12]),
            ("Cancelled", [14, 11, 9, 6, 5, 2]),
        ];
        foreach (var (status, days) in expected)
        {
            var expectedIds = days.Select(day => ids[day]).ToArray();
            Assert.Equal(expectedIds, all.Items.Where(item => item.Status == status).Select(item => item.Id));
            var filtered = await ReadSessionsAsync(owner, campaign.Id, $"?status={status}");
            Assert.Equal(expectedIds.Length, filtered.TotalCount);
            Assert.Equal(expectedIds, filtered.Items.Select(item => item.Id));
            Assert.All(filtered.Items, item => Assert.Equal(status, item.Status));
        }

        var last = await ReadSessionsAsync(owner, campaign.Id, "?status=Held&page=4&pageSize=2");
        Assert.Equal((4, 2, 7, 4, false), (last.Page, last.PageSize, last.TotalCount, last.TotalPages, last.HasNextPage));
        Assert.Equal(ids[0], Assert.Single(last.Items).Id);
        var beyond = await ReadSessionsAsync(owner, campaign.Id, "?status=Held&page=5&pageSize=2");
        Assert.Empty(beyond.Items);
        Assert.Equal(last.TotalCount, beyond.TotalCount);

        using var invalid = await owner.GetAsync($"{Route}/{campaign.Id}/sessions?status=Unknown");
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        using var response = await owner.GetAsync($"{Route}/{campaign.Id}/sessions?pageSize=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.TryGetProperty("heldCount", out _));

        _clock.Now = initialInstant.AddDays(13);
        var nextDay = await ReadSessionsAsync(owner, campaign.Id, "?status=Held&pageSize=1");
        Assert.Equal(8, nextDay.TotalCount);
        Assert.Equal(ids[12], Assert.Single(nextDay.Items).Id);
        await using var stored = Environment.CreateDbContext();
        var markers = await stored.CampaignSessions.Where(item => item.IsNotHeld).Select(item => item.Id).ToListAsync();
        Assert.Equal(new[] { ids[11], ids[14] }.Order(), markers.Order());
        Assert.False(await stored.Notifications.AnyAsync(item => item.Kind == NotificationKind.SessionCancelled
            || item.Kind == NotificationKind.SessionDateChanged));
    }

    [Fact]
    public async Task QuerySessions_OnSameDayTransfers_UsesTheLastAssignmentAndPreservesEarlierAttribution()
    {
        var creator = await Environment.CreateActorAsync("User");
        var first = await Environment.CreateActorAsync("User");
        var second = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Master attribution", false);
        await JoinAsync(campaign.Id, first.Id);
        await JoinAsync(campaign.Id, second.Id);
        await RecordSessionsAsync(campaign.Id, [StartDate.AddDays(1), StartDate.AddDays(3)]);
        _clock.Now = _clock.Now.AddDays(1);

        using var firstTransfer = await TransferMasterAsync(owner, campaign.Id, first.Id);
        using var secondTransfer = await TransferMasterAsync(owner, campaign.Id, second.Id);
        Assert.Equal(HttpStatusCode.NoContent, firstTransfer.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, secondTransfer.StatusCode);
        var before = (await ReadSessionsAsync(owner, campaign.Id)).Items.Where(item => item.Date <= StartDate.AddDays(3)).ToArray();
        Assert.Equal(new long?[] { second.Id, second.Id, creator.Id }, before.Select(item => item.MasterUserId));

        _clock.Now = _clock.Now.AddDays(1);
        using var laterTransfer = await TransferMasterAsync(owner, campaign.Id, creator.Id);
        Assert.Equal(HttpStatusCode.NoContent, laterTransfer.StatusCode);
        var after = (await ReadSessionsAsync(owner, campaign.Id)).Items.Where(item => item.Date <= StartDate.AddDays(3)).ToArray();
        Assert.Equal(before.Select(item => item.Id), after.Select(item => item.Id));
        Assert.Equal(new long?[] { creator.Id, second.Id, creator.Id }, after.Select(item => item.MasterUserId));
    }

    [Fact]
    public async Task Join_OnRollbackAndDuplicate_LeavesOnlyCommittedPeriods()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Join transaction", false);

        await JoinAsync(campaign.Id, member.Id, commit: false);
        await using (var before = Environment.CreateDbContext())
            Assert.Equal(1, await before.CampaignParticipationPeriods.CountAsync());
        await JoinAsync(campaign.Id, member.Id);
        await Assert.ThrowsAsync<ConflictException>(() => JoinAsync(campaign.Id, member.Id));
        await using (var arrange = Environment.CreateDbContext())
            await arrange.Campaigns.Where(item => item.Id == campaign.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, CampaignStatus.Ended));
        var invitee = await Environment.CreateActorAsync("User");
        await Assert.ThrowsAsync<ConflictException>(() => JoinAsync(campaign.Id, invitee.Id));
        using var transfer = await TransferMasterAsync(owner, campaign.Id, member.Id);
        using var departure = await owner.DeleteAsync($"{Route}/{campaign.Id}/participation");
        using var removal = await owner.DeleteAsync($"{Route}/{campaign.Id}/participants/{member.Id}");
        await HttpAssert.ProblemAsync(transfer, HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(departure, HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(removal, HttpStatusCode.Conflict);
        await using var after = Environment.CreateDbContext();
        Assert.Equal(2, await after.CampaignParticipationPeriods.CountAsync());
        Assert.Single(await after.CampaignMasterAssignments.ToListAsync());
        Assert.False(await after.Notifications.AnyAsync());
    }

    [Fact]
    public async Task Join_OnConcurrentRequestsForLastPlace_CommitsOnlyOnePeriod()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Last place", false);
        for (var i = 0; i < 23; i++)
            await JoinAsync(campaign.Id, (await Environment.CreateActorAsync("User")).Id);
        var first = await Environment.CreateActorAsync("User");
        var second = await Environment.CreateActorAsync("User");
        var gate = new AsyncGate(2);
        _save.BeforeSave = context => context.ChangeTracker.Entries<Campaign>()
            .Any(entry => entry.Property(item => item.Status).IsModified) ? gate.EnterAsync() : Task.CompletedTask;

        var attempts = new[]
        {
            Record.ExceptionAsync(() => JoinAsync(campaign.Id, first.Id)),
            Record.ExceptionAsync(() => JoinAsync(campaign.Id, second.Id)),
        };
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        var results = await Task.WhenAll(attempts);
        Assert.Single(results, result => result is null);
        Assert.Single(results, result => result is DbUpdateConcurrencyException);
        var rejected = results[0] is null ? second : first;
        await Assert.ThrowsAsync<ConflictException>(() => JoinAsync(campaign.Id, rejected.Id));
        _save.BeforeSave = null;
        await using var db = Environment.CreateDbContext();
        Assert.Equal(25, await db.CampaignParticipationPeriods.CountAsync(period => period.EndedAt == null));
        Assert.False(await db.CampaignParticipants.AnyAsync(participant => participant.UserId == rejected.Id));

        await db.Campaigns.Where(item => item.Id == campaign.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, CampaignStatus.Paused));
        using var recipient = Environment.CreateBearerClient(await Environment.LoginAsync(rejected));
        var invitation = await InviteAsync(owner, recipient, campaign.Id, rejected.Id);
        using var response = await RespondAsync(recipient, invitation.Id, "accept");
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Null(await db.CampaignInvitations.Where(item => item.Id == invitation.Id).Select(item => item.Decision).SingleAsync());
        Assert.Equal(25, await db.CampaignParticipationPeriods.CountAsync(period => period.EndedAt == null));
        Assert.False(await db.Notifications.AnyAsync(item => item.Kind == NotificationKind.InvitationAccepted));
    }

    [Fact]
    public async Task TransferMaster_OnConcurrentRequests_CommitsOnlyOneTransfer()
    {
        var creator = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Concurrent transfers", false);
        var first = await Environment.CreateActorAsync("User");
        var second = await Environment.CreateActorAsync("User");
        await JoinAsync(campaign.Id, first.Id);
        await JoinAsync(campaign.Id, second.Id);
        var gate = new AsyncGate(2);
        _save.BeforeSave = context => context.ChangeTracker.Entries<User>()
            .Any(entry => entry.Property(item => item.ConcurrencyStamp).IsModified) ? gate.EnterAsync() : Task.CompletedTask;

        var attempts = new[] { TransferMasterAsync(owner, campaign.Id, first.Id), TransferMasterAsync(owner, campaign.Id, second.Id) };
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        var responses = await Task.WhenAll(attempts);
        using var success = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        using var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(conflict, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        var assignments = await db.CampaignMasterAssignments.AsNoTracking().ToListAsync();
        Assert.Equal(2, assignments.Count);
        var current = Assert.Single(assignments, item => item.EndedAt == null);
        Assert.Equal(Assert.Single(assignments, item => item.UserId == creator.Id).Id, current.PreviousAssignmentId);
        Assert.Equal(2, await db.Notifications.CountAsync(item => item.Kind == NotificationKind.CampaignMasterChanged));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteAccount_OnMasterDeletion_SelectsActiveCreatorOrEarliestCurrentDate(bool creatorLeaves)
    {
        var creator = await Environment.CreateActorAsync("User");
        var master = await Environment.CreateActorAsync("User");
        var earlyOne = await Environment.CreateActorAsync("User");
        var earlyTwo = await Environment.CreateActorAsync("User");
        var later = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Succession", false);
        await JoinAsync(campaign.Id, master.Id);
        using var transfer = await TransferMasterAsync(owner, campaign.Id, master.Id);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);
        using var departure = await owner.DeleteAsync($"{Route}/{campaign.Id}/participation");
        Assert.Equal(HttpStatusCode.NoContent, departure.StatusCode);
        await JoinAsync(campaign.Id, earlyOne.Id);
        await JoinAsync(campaign.Id, earlyTwo.Id);
        _clock.Now = _clock.Now.AddDays(1);
        await JoinAsync(campaign.Id, later.Id);
        if (!creatorLeaves)
            await JoinAsync(campaign.Id, creator.Id);
        await using (var arrange = Environment.CreateDbContext())
            await arrange.Campaigns.Where(item => item.Id == campaign.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, CampaignStatus.Ended));

        using var deletion = await admin.DeleteAsync($"/api/users/{master.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        using var nonMasterDeletion = await admin.DeleteAsync($"/api/users/{later.Id}");
        Assert.Equal(HttpStatusCode.NoContent, nonMasterDeletion.StatusCode);

        await using var db = Environment.CreateDbContext();
        var successor = await db.CampaignMasterAssignments.AsNoTracking().SingleAsync(item => item.EndedAt == null);
        if (creatorLeaves)
            Assert.Contains(successor.UserId, new[] { earlyOne.Id, earlyTwo.Id });
        else
            Assert.Equal(creator.Id, successor.UserId);
        Assert.Equal(CampaignHistoryCause.AccountDeletionSuccession, successor.StartCause);
        Assert.NotNull(successor.PreviousAssignmentId);
        Assert.False(await db.CampaignCompletions.AnyAsync());
        Assert.Equal(CampaignStatus.Ended, await db.Campaigns.Select(item => item.Status).SingleAsync());
        var history = (await ReadHistoryAsync(admin, campaign.Id)).Items;
        Assert.Equal(2, history.Count(item => item.Kind == "CampaignParticipationEnded" && item.Context.Cause == "AccountDeletion"));
        Assert.Single(history, item => item.Kind == "CampaignMasterChanged" && item.Context.Cause == "AccountDeletionSuccession");
        Assert.DoesNotContain(history, item => item.Kind == "CampaignMasterAssignmentEnded");
        var notices = await db.Notifications.AsNoTracking().Where(item => item.ActorUserId == successor.StartedByUserId).ToListAsync();
        var expectedRecipients = creatorLeaves ? new[] { earlyOne.Id, earlyTwo.Id } : new[] { creator.Id, earlyOne.Id, earlyTwo.Id };
        Assert.Equal(expectedRecipients.Order(), notices.Select(item => item.RecipientId).Order());
        Assert.All(notices, item => Assert.Equal((NotificationKind.CampaignMasterChanged, master.Id, successor.UserId),
            (item.Kind, item.PreviousMasterUserId, item.NewMasterUserId)));
    }

    [Fact]
    public async Task DeleteAccount_OnPostgresDeadlockDuringSuccession_RollsBackWithoutRetry()
    {
        var creator = await Environment.CreateActorAsync("User");
        var master = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Deadlock rollback", false);
        await JoinAsync(campaign.Id, master.Id);
        await JoinAsync(campaign.Id, member.Id);
        using var transfer = await TransferMasterAsync(owner, campaign.Id, master.Id);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);
        var historyRoute = $"{Route}/{campaign.Id}/history";
        var priorHistory = await admin.GetStringAsync(historyRoute);
        await using var before = Environment.CreateDbContext();
        var priorNotices = await before.Notifications.AsNoTracking().OrderBy(item => item.Id).Select(item => item.Id).ToListAsync();
        var priorStamp = await before.Users.Where(user => user.Id == master.Id).Select(user => user.SecurityStamp).SingleAsync();
        const string providerMessage = "private-deadlock-fixture";
        var attempts = 0;
        var noticeSaves = 0;
        var injections = 0;
        _save.BeforeSave = context =>
        {
            if (context.ChangeTracker.Entries<User>().Any(entry => entry.Entity.Id == master.Id
                    && entry.Entity.DeletedAt != null && entry.Property(user => user.DeletedAt).IsModified))
                Interlocked.Increment(ref attempts);
            if (context.ChangeTracker.Entries<Notification>().Any(entry => entry.State == EntityState.Added
                    && entry.Entity.PreviousMasterUserId == master.Id) && Interlocked.Increment(ref noticeSaves) == 2)
            {
                Interlocked.Increment(ref injections);
                return Task.FromException(new DbUpdateException("fixture",
                    new PostgresException(providerMessage, "ERROR", "ERROR", PostgresErrorCodes.DeadlockDetected)));
            }
            return Task.CompletedTask;
        };

        using var response = await admin.DeleteAsync($"/api/users/{master.Id}");

        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(providerMessage, body, StringComparison.Ordinal);
        Assert.DoesNotContain(PostgresErrorCodes.DeadlockDetected, body, StringComparison.Ordinal);
        Assert.Equal(1, attempts);
        Assert.Equal(1, injections);
        Assert.Equal(2, noticeSaves);
        await using var db = Environment.CreateDbContext();
        var account = await db.Users.AsNoTracking().SingleAsync(user => user.Id == master.Id);
        Assert.Null(account.DeletedAt);
        Assert.Equal(priorStamp, account.SecurityStamp);
        Assert.Equal(3, await db.CampaignParticipationPeriods.CountAsync(period => period.EndedAt == null));
        Assert.Equal(2, await db.CampaignMasterAssignments.CountAsync());
        Assert.Equal(master.Id, await db.CampaignMasterAssignments.Where(item => item.EndedAt == null)
            .Select(item => item.UserId).SingleAsync());
        Assert.Equal(priorHistory, await admin.GetStringAsync(historyRoute));
        Assert.Equal(priorNotices, await db.Notifications.AsNoTracking().OrderBy(item => item.Id).Select(item => item.Id).ToListAsync());
    }

    [Fact]
    public async Task Invitation_OnAcceptanceAndReturn_KeepsParticipationAndNotifiesOriginalSender()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        var nextMaster = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var recipient = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var master = Environment.CreateBearerClient(await Environment.LoginAsync(nextMaster));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Invitation campaign", true);
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var logo = await UploadPictureAsync(admin, $"/api/games/{campaign.GameId}/logo", Png);
        logo.EnsureSuccessStatusCode();
        using var avatar = await UploadPictureAsync(owner, "/api/users/me/profile-picture", Png);
        avatar.EnsureSuccessStatusCode();
        await JoinAsync(campaign.Id, nextMaster.Id);
        var invitation = await InviteAsync(owner, recipient, campaign.Id, member.Id);
        Assert.Equal((campaign.Name, "Ongoing", creator.Id, creator.UserName),
            (invitation.CampaignName, invitation.CampaignStatus, invitation.SenderUserId, invitation.SenderUsername));
        var received = await recipient.GetFromJsonAsync<PagedResponse<NotificationResponse>>("/api/notifications");
        var notice = Assert.Single(received!.Items, item => item.Kind == "InvitationReceived");
        Assert.Equal((creator.Id, campaign.Id, invitation.Id),
            (notice.Context.ActorUserId, notice.Context.CampaignId!.Value, notice.Context.InvitationId!.Value));
        var card = Assert.IsType<CampaignInvitationResponse>(notice.PendingInvitation);
        var page = await recipient.GetFromJsonAsync<PagedResponse<CampaignResponse>>($"{Route}?id={campaign.Id}");
        var logoId = Assert.IsType<long>(Assert.Single(page!.Items).GameLogoId);
        Assert.Equal(logoId, invitation.GameLogoId);
        Assert.Equal(logoId, card.GameLogoId);
        Assert.Equal(logoId, notice.GameLogoId);
        Assert.Equal(campaign.Name, notice.CampaignName);
        Assert.NotNull(invitation.SenderProfilePictureId);
        Assert.Equal(invitation.SenderProfilePictureId, notice.Actor?.ProfilePictureId);
        Assert.Equal(invitation.SenderProfilePictureId, card.SenderProfilePictureId);
        Assert.Equal((invitation.Id, invitation.CampaignName, invitation.SenderUsername),
            (card.Id, card.CampaignName, card.SenderUsername));
        using var mark = await recipient.PostAsJsonAsync("/api/notifications/seen",
            new MarkNotificationsAsSeenRequest { NotificationIds = [notice.Id] });
        Assert.Equal(HttpStatusCode.NoContent, mark.StatusCode);
        using var transfer = await TransferMasterAsync(owner, campaign.Id, nextMaster.Id);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);
        using var creatorLeaves = await owner.DeleteAsync($"{Route}/{campaign.Id}/participation");
        Assert.Equal(HttpStatusCode.NoContent, creatorLeaves.StatusCode);
        _clock.Now = _clock.Now.AddDays(31);
        var expired = await recipient.GetFromJsonAsync<PagedResponse<NotificationResponse>>("/api/notifications?filter=all");
        Assert.DoesNotContain(expired!.Items, item => item.Id == notice.Id);
        Assert.Equal(invitation.Id, Assert.Single((await PendingAsync(recipient)).Items).Id);
        Assert.Empty((await PendingAsync(owner)).Items);
        using var wrongRecipient = await RespondAsync(master, invitation.Id, "accept");
        await HttpAssert.ProblemAsync(wrongRecipient, HttpStatusCode.NotFound);

        using var accept = await RespondAsync(recipient, invitation.Id, "accept");
        Assert.Equal(HttpStatusCode.NoContent, accept.StatusCode);
        Assert.Empty((await PendingAsync(recipient)).Items);
        using var repeat = await RespondAsync(recipient, invitation.Id, "decline");
        await HttpAssert.ProblemAsync(repeat, HttpStatusCode.Conflict);
        using var leave = await recipient.DeleteAsync($"{Route}/{campaign.Id}/participation");
        Assert.Equal(HttpStatusCode.NoContent, leave.StatusCode);
        var returnInvitation = await InviteAsync(master, recipient, campaign.Id, member.Id);
        using var returnResponse = await RespondAsync(recipient, returnInvitation.Id, "accept");
        Assert.Equal(HttpStatusCode.NoContent, returnResponse.StatusCode);
        var inbox = await recipient.GetFromJsonAsync<PagedResponse<NotificationResponse>>("/api/notifications");
        Assert.Null(Assert.Single(inbox!.Items, item => item.Context.InvitationId == returnInvitation.Id)
            .PendingInvitation);

        await using var db = Environment.CreateDbContext();
        var participant = await db.CampaignParticipants.Include(item => item.Periods).SingleAsync(item => item.UserId == member.Id);
        Assert.Equal(2, participant.Periods.Count);
        var active = Assert.Single(participant.Periods, period => period.EndedAt is null);
        Assert.Equal(StartDate.AddDays(31), active.StartedOn);
        Assert.Equal(_clock.Now.UtcDateTime, active.StartedAt);
        Assert.Equal(member.Id, active.StartedByUserId);
        Assert.Equal(CampaignHistoryCause.InvitationAccepted, active.StartCause);
        var accepted = Assert.Single(await db.Notifications.Where(item => item.RecipientId == creator.Id
            && item.Kind == NotificationKind.InvitationAccepted).ToListAsync());
        Assert.Equal((member.Id, campaign.Id, invitation.Id),
            (accepted.ActorUserId, accepted.CampaignId!.Value, accepted.InvitationId!.Value));
    }

    [Fact]
    public async Task Invitation_OnEndedCampaign_RejectsSendAndAcceptButAllowsDecline()
    {
        var member = await Environment.CreateActorAsync("User");
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var recipient = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Ended campaign", false);
        var invitation = await InviteAsync(owner, recipient, campaign.Id, member.Id);
        using var completed = await UpdateStatusAsync(owner, campaign.Id, "Ended");
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        await using var db = Environment.CreateDbContext();

        using var send = await SendInvitationAsync(owner, campaign.Id, member.Id);
        await HttpAssert.ProblemAsync(send, HttpStatusCode.Conflict);
        using var accept = await RespondAsync(recipient, invitation.Id, "accept");
        await HttpAssert.ProblemAsync(accept, HttpStatusCode.Conflict);
        Assert.Equal("Ended", Assert.Single((await PendingAsync(recipient)).Items).CampaignStatus);
        using var decline = await RespondAsync(recipient, invitation.Id, "decline");
        Assert.Equal(HttpStatusCode.NoContent, decline.StatusCode);

        Assert.Empty((await PendingAsync(recipient)).Items);
        Assert.Equal(CampaignInvitationDecision.Declined, await db.CampaignInvitations.Select(item => item.Decision).SingleAsync());
        Assert.Equal(1, await db.CampaignParticipationPeriods.CountAsync());
        var notice = await db.Notifications.SingleAsync(item => item.Kind == NotificationKind.InvitationDeclined);
        Assert.Equal((invitation.SenderUserId, member.Id, campaign.Id, invitation.Id),
            (notice.RecipientId, notice.ActorUserId, notice.CampaignId!.Value, notice.InvitationId!.Value));
    }

    [Fact]
    public async Task Invitation_OnUnauthorizedOrUnavailableTarget_DoesNotSend()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        var deleted = await Environment.CreateActorAsync("User");
        var banned = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var recipient = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var anonymous = Environment.CreateClient();
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Private invitations", false);
        using var deletion = await admin.DeleteAsync($"/api/users/{deleted.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        await using var db = Environment.CreateDbContext();
        db.UserBans.Add(new UserBan
        {
            UserId = banned.Id,
            BannedByUserId = creator.Id,
            Reason = "Campaign fixture",
            BannedAt = _clock.Now.UtcDateTime,
        });
        await db.SaveChangesAsync();

        using var denied = await SendInvitationAsync(staff, campaign.Id, member.Id);
        await HttpAssert.ProblemAsync(denied, HttpStatusCode.Forbidden);
        using var unauthenticated = await anonymous.GetAsync(InvitationsRoute);
        await HttpAssert.ProblemAsync(unauthenticated, HttpStatusCode.Unauthorized);
        foreach (var target in new[] { deleted.Id, banned.Id, long.MaxValue })
        {
            using var unavailable = await SendInvitationAsync(owner, campaign.Id, target);
            await HttpAssert.ProblemAsync(unavailable, HttpStatusCode.NotFound);
        }
        var invitation = await InviteAsync(owner, recipient, campaign.Id, member.Id);
        await JoinAsync(campaign.Id, member.Id);
        using var active = await SendInvitationAsync(owner, campaign.Id, member.Id);
        await HttpAssert.ProblemAsync(active, HttpStatusCode.Conflict);
        using var duplicateJoin = await RespondAsync(recipient, invitation.Id, "accept");
        await HttpAssert.ProblemAsync(duplicateJoin, HttpStatusCode.Conflict);
        db.UserBans.Add(new UserBan
        {
            UserId = creator.Id,
            BannedAt = _clock.Now.UtcDateTime,
            Reason = "Hide sender profile",
        });
        await db.SaveChangesAsync();
        using var body = JsonDocument.Parse(await recipient.GetStringAsync(InvitationsRoute));
        var pending = body.RootElement.GetProperty("items")[0];
        Assert.Equal(invitation.Id, pending.GetProperty("id").GetInt64());
        Assert.Equal(creator.Id, pending.GetProperty("senderUserId").GetInt64());
        Assert.False(pending.TryGetProperty("senderUsername", out _));
        Assert.False(pending.TryGetProperty("senderProfilePictureId", out _));
        var inbox = await recipient.GetFromJsonAsync<PagedResponse<NotificationResponse>>("/api/notifications");
        Assert.Null(Assert.Single(inbox!.Items).Actor);
        Assert.Equal(1, await db.Notifications.CountAsync());
    }

    [Fact]
    public async Task Invitation_OnConcurrentManagers_KeepsOnePendingInvitation()
    {
        var creator = await Environment.CreateActorAsync("User");
        var nextMaster = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var master = Environment.CreateBearerClient(await Environment.LoginAsync(nextMaster));
        using var recipient = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Concurrent invitation", false);
        await JoinAsync(campaign.Id, nextMaster.Id);
        using var transfer = await TransferMasterAsync(owner, campaign.Id, nextMaster.Id);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);
        var gate = new AsyncGate(2);
        _query.BeforeRead = sql => sql.Contains("FROM \"Campaigns\"", StringComparison.Ordinal)
            ? gate.EnterAsync() : Task.CompletedTask;
        var attempts = new[] { SendInvitationAsync(owner, campaign.Id, member.Id), SendInvitationAsync(master, campaign.Id, member.Id) };
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        var results = await Task.WhenAll(attempts);
        using var first = results[0];
        using var second = results[1];
        _query.BeforeRead = null;
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Created);
        var conflict = Assert.Single(results, response => response.StatusCode != HttpStatusCode.Created);
        await HttpAssert.ProblemAsync(conflict, HttpStatusCode.Conflict);
        using var repeat = await SendInvitationAsync(master, campaign.Id, member.Id);
        await HttpAssert.ProblemAsync(repeat, HttpStatusCode.Conflict);
        Assert.Single((await PendingAsync(recipient)).Items);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(1, await db.Notifications.CountAsync(item => item.Kind == NotificationKind.InvitationReceived));
    }

    [Fact]
    public async Task Invitation_OnFailedAndConcurrentResponses_LeavesOnlyTheWinningDecision()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var recipient = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Response race", false);
        var invitation = await InviteAsync(owner, recipient, campaign.Id, member.Id);
        _save.BeforeSave = context => context.ChangeTracker.Entries<Notification>().Any(entry => entry.State == EntityState.Added
                && entry.Entity.Kind == NotificationKind.InvitationAccepted)
            ? Task.FromException(new InvalidOperationException("injected-invitation-notification-failure")) : Task.CompletedTask;

        using var failed = await RespondAsync(recipient, invitation.Id, "accept");
        await HttpAssert.ProblemAsync(failed, HttpStatusCode.InternalServerError);
        await using var db = Environment.CreateDbContext();
        Assert.Null(await db.CampaignInvitations.Select(item => item.Decision).SingleAsync());
        Assert.Equal(1, await db.CampaignParticipationPeriods.CountAsync());
        Assert.Equal(1, await db.Notifications.CountAsync());

        var gate = new AsyncGate(2);
        var firstAccount = creator.Id < member.Id ? creator.Id : member.Id;
        _save.BeforeSave = context => context.ChangeTracker.Entries<User>().Any(entry => entry.Entity.Id == firstAccount
                && entry.Property(user => user.ConcurrencyStamp).IsModified) ? gate.EnterAsync() : Task.CompletedTask;
        var attempts = new[] { RespondAsync(recipient, invitation.Id, "accept"), RespondAsync(recipient, invitation.Id, "decline") };
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        var results = await Task.WhenAll(attempts);
        using var accept = results[0];
        using var decline = results[1];
        var accepted = accept.StatusCode == HttpStatusCode.NoContent;
        Assert.Equal(HttpStatusCode.NoContent, (accepted ? accept : decline).StatusCode);
        await HttpAssert.ProblemAsync(accepted ? decline : accept, HttpStatusCode.Conflict);
        Assert.Equal(accepted ? CampaignInvitationDecision.Accepted : CampaignInvitationDecision.Declined,
            await db.CampaignInvitations.Select(item => item.Decision).SingleAsync());
        Assert.Equal(accepted ? 2 : 1, await db.CampaignParticipationPeriods.CountAsync());
        Assert.Equal(1, await db.Notifications.CountAsync(item => item.RecipientId == creator.Id));
    }

    [Fact]
    public async Task Invitation_OnDeletionDuringResponse_RemovesPendingButKeepsEarlierDecisions()
    {
        var creator = await Environment.CreateActorAsync("User");
        var member = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var recipient = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var anotherSender = Environment.CreateBearerClient(await Environment.LoginAsync(other));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var game = await AddGameAsync();
        var campaign = await CreateAsync(owner, game, "Outgoing invitations", false);
        var otherCampaign = await CreateAsync(anotherSender, game, "Incoming invitations", false);
        var earlier = await InviteAsync(owner, recipient, campaign.Id, member.Id);
        using var decline = await RespondAsync(recipient, earlier.Id, "decline");
        Assert.Equal(HttpStatusCode.NoContent, decline.StatusCode);
        var pending = await InviteAsync(owner, recipient, campaign.Id, member.Id);
        _clock.Now = _clock.Now.AddSeconds(1);
        var second = await InviteAsync(anotherSender, recipient, otherCampaign.Id, member.Id);
        var firstPage = await PendingAsync(recipient, "?pageSize=1");
        Assert.Equal(2, firstPage.TotalCount);
        Assert.Equal(second.Id, Assert.Single(firstPage.Items).Id);
        Assert.Equal(pending.Id, Assert.Single((await PendingAsync(recipient, "?page=2&pageSize=1")).Items).Id);
        var gate = new AsyncGate();
        _save.BeforeSave = context => context.ChangeTracker.Entries<CampaignInvitation>().Any(entry => entry.Entity.Id == pending.Id)
            && context.ChangeTracker.Entries<User>().Any(entry => entry.Property(user => user.ConcurrencyStamp).IsModified)
                ? gate.EnterAsync() : Task.CompletedTask;
        var response = RespondAsync(recipient, pending.Id, "accept");
        try
        {
            await gate.Arrived;
            using var delete = await admin.DeleteAsync($"/api/users/{creator.Id}");
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var rejected = await response;
        await HttpAssert.ProblemAsync(rejected, HttpStatusCode.Conflict);
        Assert.Equal(second.Id, Assert.Single((await PendingAsync(recipient)).Items).Id);
        using var deleteRecipient = await admin.DeleteAsync($"/api/users/{member.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteRecipient.StatusCode);

        await using var db = Environment.CreateDbContext();
        var retained = await db.CampaignInvitations.SingleAsync();
        Assert.Equal(earlier.Id, retained.Id);
        Assert.Equal(CampaignInvitationDecision.Declined, retained.Decision);
        Assert.False(await db.CampaignParticipants.AnyAsync(item => item.UserId == member.Id));
        Assert.False(await db.Notifications.AnyAsync(item => item.Kind == NotificationKind.InvitationAccepted));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Characters_OnStateChanges_RetainsIndependentPeriodsAndPagesSavedCharacters(bool isOneshot)
    {
        var member = await Environment.CreateActorAsync("User");
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var anonymous = Environment.CreateClient();
        var game = await AddGameAsync();
        var campaign = await CreateAsync(owner, game, "Characters", isOneshot);
        var other = await CreateAsync(owner, game, "Other campaign", isOneshot);
        await JoinAsync(campaign.Id, member.Id);
        var path = $"{Route}/{campaign.Id}/characters";
        var started = _clock.Now.UtcDateTime;
        var first = await CreateCharacterAsync(participant, path, "Amber");
        var second = await CreateCharacterAsync(participant, path, "Briar", false);
        var activeToo = await CreateCharacterAsync(participant, path, "Cedar");
        Assert.Equal((member.Id, true, null), (first.UserId, first.IsActive, first.PictureId));
        Assert.False(second.IsActive);
        Assert.True(activeToo.IsActive);
        using var empty = await reader.GetAsync($"{Route}/{other.Id}/characters");
        Assert.Equal(0, (await empty.Content.ReadFromJsonAsync<PagedResponse<CampaignCharacterResponse>>())!.TotalCount);
        using var wrongCampaign = await reader.GetAsync($"{Route}/{other.Id}/characters/{first.Id}");
        await HttpAssert.ProblemAsync(wrongCampaign, HttpStatusCode.NotFound);
        using var denied = await anonymous.GetAsync($"{path}/{first.Id}");
        await HttpAssert.ProblemAsync(denied, HttpStatusCode.Unauthorized);
        using var deniedList = await anonymous.GetAsync(path);
        await HttpAssert.ProblemAsync(deniedList, HttpStatusCode.Unauthorized);
        var page = await reader.GetFromJsonAsync<PagedResponse<CampaignCharacterResponse>>($"{path}?page=2&pageSize=1");
        Assert.Equal(3, page!.TotalCount);
        Assert.Equal(second.Id, Assert.Single(page.Items).Id);

        _clock.Now = _clock.Now.AddHours(4);
        var ended = _clock.Now.UtcDateTime;
        using var deactivate = await UpdateCharacterAsync(participant, $"{path}/{first.Id}", "Amber", false);
        Assert.False((await deactivate.Content.ReadFromJsonAsync<CampaignCharacterResponse>())!.IsActive);
        _clock.Now = _clock.Now.AddHours(1);
        var restarted = _clock.Now.UtcDateTime;
        using var activate = await UpdateCharacterAsync(participant, $"{path}/{first.Id}", "Amber", true);
        Assert.True((await activate.Content.ReadFromJsonAsync<CampaignCharacterResponse>())!.IsActive);
        _clock.Now = _clock.Now.AddHours(1);
        var renamed = " " + new string('x', 196) + "🚀 ";
        using var rename = await UpdateCharacterAsync(participant, $"{path}/{first.Id}", renamed, true);
        Assert.Equal(renamed, (await rename.Content.ReadFromJsonAsync<CampaignCharacterResponse>())!.Name);

        await using var db = Environment.CreateDbContext();
        var periods = await db.CampaignCharacterActivityPeriods.AsNoTracking().Where(period => period.CharacterId == first.Id)
            .OrderBy(period => period.StartedAt).ToListAsync();
        Assert.Collection(periods,
            period => Assert.Equal((StartDate, started, StartDate.AddDays(1), ended),
                (period.StartedOn, period.StartedAt, period.EndedOn!.Value, period.EndedAt!.Value)),
            period =>
            {
                Assert.Equal((StartDate.AddDays(1), restarted), (period.StartedOn, period.StartedAt));
                Assert.Null(period.EndedOn);
                Assert.Null(period.EndedAt);
            });
        Assert.False(await db.CampaignCharacterActivityPeriods.AnyAsync(period => period.CharacterId == second.Id));
        Assert.Equal(started, await db.CampaignCharacterActivityPeriods.Where(period => period.CharacterId == activeToo.Id)
            .Select(period => period.StartedAt).SingleAsync());
        Assert.Equal(2, await db.CampaignParticipationPeriods.CountAsync(period => period.EndedAt == null
            && db.CampaignParticipants.Any(row => row.Id == period.ParticipantId && row.CampaignId == campaign.Id)));
        Assert.False(await db.Notifications.AnyAsync());
    }

    [Fact]
    public async Task Characters_OnRoleStatusAndValidationChanges_EnforcesCurrentEligibility()
    {
        var member = await Environment.CreateActorAsync("User");
        var creator = await Environment.CreateActorAsync("User");
        var outsider = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(creator));
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var otherParticipant = Environment.CreateBearerClient(await Environment.LoginAsync(outsider));
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Character permissions", false);
        await JoinAsync(campaign.Id, member.Id);
        await JoinAsync(campaign.Id, outsider.Id);
        var path = $"{Route}/{campaign.Id}/characters";
        using var masterCreate = await owner.PostAsJsonAsync(path, new { name = "Master character" });
        await HttpAssert.ProblemAsync(masterCreate, HttpStatusCode.Forbidden);
        using var staffCreate = await staff.PostAsJsonAsync(path, new { name = "Staff character" });
        await HttpAssert.ProblemAsync(staffCreate, HttpStatusCode.Forbidden);
        foreach (var name in new[] { " \t", "a\0b", new string('x', 199) + "🚀" })
        {
            using var invalid = await participant.PostAsJsonAsync(path, new { name });
            await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        }
        var character = await CreateCharacterAsync(participant, path, "First");
        var item = $"{path}/{character.Id}";
        using var wrongOwner = await UpdateCharacterAsync(otherParticipant, item, "Not mine", false);
        await HttpAssert.ProblemAsync(wrongOwner, HttpStatusCode.Forbidden);
        using var missingName = await participant.PutAsJsonAsync(item, new { isActive = false });
        await HttpAssert.ProblemAsync(missingName, HttpStatusCode.BadRequest);
        using var missingState = await participant.PutAsJsonAsync(item, new { name = "Without state" });
        await HttpAssert.ProblemAsync(missingState, HttpStatusCode.BadRequest);
        Assert.Equal("First", (await participant.GetFromJsonAsync<CampaignCharacterResponse>(item))!.Name);

        using var transfer = await TransferMasterAsync(owner, campaign.Id, member.Id);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);
        using var masterDelete = await participant.DeleteAsync(item);
        await HttpAssert.ProblemAsync(masterDelete, HttpStatusCode.Forbidden);
        Assert.True((await staff.GetFromJsonAsync<CampaignCharacterResponse>(item))!.IsActive);
        using var restoreMaster = await TransferMasterAsync(participant, campaign.Id, creator.Id);
        Assert.Equal(HttpStatusCode.NoContent, restoreMaster.StatusCode);
        using var pause = await UpdateStatusAsync(owner, campaign.Id, "Paused");
        Assert.Equal(HttpStatusCode.OK, pause.StatusCode);
        using var paused = await UpdateCharacterAsync(participant, item, "Renamed", false);
        Assert.Equal(HttpStatusCode.OK, paused.StatusCode);
        using var end = await UpdateStatusAsync(owner, campaign.Id, "Ended");
        Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        using var blocked = await UpdateCharacterAsync(participant, item, "Blocked", true);
        await HttpAssert.ProblemAsync(blocked, HttpStatusCode.Conflict);
        Assert.False((await staff.GetFromJsonAsync<CampaignCharacterResponse>(item))!.IsActive);
        using var reactivate = await UpdateStatusAsync(owner, campaign.Id, "Ongoing");
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        using var allowed = await UpdateCharacterAsync(participant, item, "Allowed", true);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.CampaignCharacterActivityPeriods.CountAsync(period => period.CharacterId == character.Id));
    }

    [Theory]
    [InlineData("leave")]
    [InlineData("remove")]
    [InlineData("delete")]
    public async Task Characters_OnParticipationEnd_ClosesOpenPeriodsWithoutDeletingRecords(string operation)
    {
        var member = await Environment.CreateActorAsync("User");
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Character departure", false);
        await JoinAsync(campaign.Id, member.Id);
        var path = $"{Route}/{campaign.Id}/characters";
        var first = await CreateCharacterAsync(participant, path, "First");
        var second = await CreateCharacterAsync(participant, path, "Second");
        var inactive = await CreateCharacterAsync(participant, path, "Inactive", false);
        _clock.Now = _clock.Now.AddHours(4);
        if (operation == "leave")
        {
            _save.BeforeSave = db => db.ChangeTracker.Entries<Notification>().Any(entry =>
                entry.State == EntityState.Added && entry.Entity.Kind == NotificationKind.CampaignParticipantLeft)
                ? throw new InvalidOperationException("injected participation notification failure") : Task.CompletedTask;
            using var failure = await participant.DeleteAsync($"{Route}/{campaign.Id}/participation");
            await HttpAssert.ProblemAsync(failure, HttpStatusCode.InternalServerError);
            _save.BeforeSave = null;
            await using var snapshot = Environment.CreateDbContext();
            Assert.Equal(2, await snapshot.CampaignParticipationPeriods.CountAsync(period => period.EndedAt == null));
            Assert.Equal(2, await snapshot.CampaignCharacterActivityPeriods.CountAsync(period => period.EndedAt == null));
        }

        using var response = operation switch
        {
            "leave" => await participant.DeleteAsync($"{Route}/{campaign.Id}/participation"),
            "remove" => await owner.DeleteAsync($"{Route}/{campaign.Id}/participants/{member.Id}"),
            _ => await admin.DeleteAsync($"/api/users/{member.Id}"),
        };
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var read = await owner.GetAsync(path);
        var saved = await read.Content.ReadFromJsonAsync<PagedResponse<CampaignCharacterResponse>>();
        Assert.Equal(new[] { first.Id, second.Id, inactive.Id }.Order(), saved!.Items.Select(item => item.Id).Order());
        Assert.All(saved.Items, item => Assert.False(item.IsActive));
        await using var db = Environment.CreateDbContext();
        var membership = await db.CampaignParticipationPeriods.AsNoTracking().SingleAsync(period => period.EndedAt != null);
        var closed = await db.CampaignCharacterActivityPeriods.AsNoTracking().ToListAsync();
        Assert.Equal(2, closed.Count);
        Assert.All(closed, period => Assert.Equal((membership.EndedOn, membership.EndedAt), (period.EndedOn, period.EndedAt)));
        if (operation == "leave")
        {
            using var rejected = await UpdateCharacterAsync(participant, $"{path}/{first.Id}", "First", true);
            await HttpAssert.ProblemAsync(rejected, HttpStatusCode.Forbidden);
            var invitation = await InviteAsync(owner, participant, campaign.Id, member.Id);
            using var returned = await RespondAsync(participant, invitation.Id, "accept");
            Assert.Equal(HttpStatusCode.NoContent, returned.StatusCode);
            Assert.False((await participant.GetFromJsonAsync<CampaignCharacterResponse>($"{path}/{first.Id}"))!.IsActive);
            using var active = await UpdateCharacterAsync(participant, $"{path}/{first.Id}", "First", true);
            Assert.Equal(HttpStatusCode.OK, active.StatusCode);
            Assert.Equal(2, await db.CampaignCharacterActivityPeriods.CountAsync(period => period.CharacterId == first.Id));
        }
    }

    [Fact]
    public async Task CampaignPicture_OnMasterTransfer_AllowsBothManagersAndRetiresReplacedFiles()
    {
        var member = await Environment.CreateActorAsync("User");
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Picture", true);
        await JoinAsync(campaign.Id, member.Id);
        var path = $"{Route}/{campaign.Id}/picture";
        using var denied = await UploadPictureAsync(participant, path, Png);
        await HttpAssert.ProblemAsync(denied, HttpStatusCode.Forbidden);
        using var transfer = await TransferMasterAsync(owner, campaign.Id, member.Id);
        transfer.EnsureSuccessStatusCode();
        using var first = await UploadPictureAsync(owner, path, Png);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var page = await reader.GetFromJsonAsync<PagedResponse<CampaignResponse>>($"{Route}?id={campaign.Id}");
        var file = $"/api/files/{Assert.Single(page!.Items).PictureId}";
        Assert.Equal(Png, await reader.GetByteArrayAsync(file));
        using var replacement = await UploadPictureAsync(participant, path, Png);
        Assert.Equal(HttpStatusCode.OK, replacement.StatusCode);
        using var retired = await reader.GetAsync(file);
        Assert.Equal(HttpStatusCode.NotFound, retired.StatusCode);
        using var remove = await owner.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
        using var end = await UpdateStatusAsync(owner, campaign.Id, "Ended");
        end.EnsureSuccessStatusCode();
        using var closed = await UploadPictureAsync(owner, path, Png);
        await HttpAssert.ProblemAsync(closed, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CharacterPicture_OnReplacementFailureRemovalAndHardDelete_PreservesOrRetiresCurrentFile()
    {
        var member = await Environment.CreateActorAsync("User");
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var participant = Environment.CreateBearerClient(await Environment.LoginAsync(member));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var anonymous = Environment.CreateClient();
        var campaign = await CreateAsync(owner, await AddGameAsync(), "Character picture", false);
        await JoinAsync(campaign.Id, member.Id);
        var path = $"{Route}/{campaign.Id}/characters";
        var character = await CreateCharacterAsync(participant, path, "Pictured");
        var sibling = await CreateCharacterAsync(participant, path, "Keep");
        var item = $"{path}/{character.Id}";
        var picture = $"{item}/picture";
        var png = Png;
        using var first = await UploadPictureAsync(participant, picture, png);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var firstId = (await first.Content.ReadFromJsonAsync<StoredFilePictureResponse>())!.Id;
        var firstFile = $"/api/files/{firstId}";
        Assert.Equal(firstFile, first.Headers.Location?.OriginalString);
        using var hidden = await anonymous.GetAsync(firstFile);
        await HttpAssert.ProblemAsync(hidden, HttpStatusCode.Unauthorized);
        Assert.Equal(png, await reader.GetByteArrayAsync(firstFile));
        using var invalid = await UploadPictureAsync(participant, picture, [1, 2, 3]);
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);

        _save.BeforeSave = db => db.ChangeTracker.Entries<StoredFile>().Any(entry => entry.State == EntityState.Added)
            ? throw new InvalidOperationException("injected picture save failure") : Task.CompletedTask;
        using var failed = await UploadPictureAsync(participant, picture, png);
        await HttpAssert.ProblemAsync(failed, HttpStatusCode.InternalServerError);
        _save.BeforeSave = null;
        Assert.Single(Directory.GetFiles(Environment.Settings["FileStorage:RootPath"]!));
        Assert.Equal(firstId, (await reader.GetFromJsonAsync<CampaignCharacterResponse>(item))!.PictureId);
        Assert.Equal(png, await reader.GetByteArrayAsync(firstFile));

        using var replace = await UploadPictureAsync(participant, picture, png);
        Assert.Equal(HttpStatusCode.OK, replace.StatusCode);
        var secondId = (await replace.Content.ReadFromJsonAsync<StoredFilePictureResponse>())!.Id;
        Assert.NotEqual(firstId, secondId);
        using var retired = await reader.GetAsync(firstFile);
        await HttpAssert.ProblemAsync(retired, HttpStatusCode.NotFound);
        using var remove = await participant.DeleteAsync(picture);
        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
        var unchanged = await reader.GetFromJsonAsync<CampaignCharacterResponse>(item);
        Assert.Equal(("Pictured", true, null), (unchanged!.Name, unchanged.IsActive, unchanged.PictureId));
        using var again = await UploadPictureAsync(participant, picture, png);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        var current = again.Headers.Location!.OriginalString;
        using var deactivate = await UpdateCharacterAsync(participant, item, "Pictured", false);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        Assert.Equal(png, await reader.GetByteArrayAsync(current));
        using var reactivate = await UpdateCharacterAsync(participant, item, "Pictured", true);
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.CampaignCharacterActivityPeriods.CountAsync(period => period.CharacterId == character.Id));
        using var delete = await participant.DeleteAsync(item);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        using var missingCharacter = await reader.GetAsync(item);
        await HttpAssert.ProblemAsync(missingCharacter, HttpStatusCode.NotFound);
        using var missingFile = await reader.GetAsync(current);
        await HttpAssert.ProblemAsync(missingFile, HttpStatusCode.NotFound);
        Assert.Equal(sibling.Id, await db.CampaignCharacters.Select(row => row.Id).SingleAsync());
        Assert.Equal(sibling.Id, await db.CampaignCharacterActivityPeriods.Select(row => row.CharacterId).SingleAsync());
        Assert.False(await db.StoredFiles.AnyAsync());
        Assert.Empty(Directory.GetFiles(Environment.Settings["FileStorage:RootPath"]!));
    }

    private static async Task<CampaignCharacterResponse> CreateCharacterAsync(HttpClient actor, string path, string name,
        bool? isActive = null)
    {
        using var response = isActive is { } state
            ? await actor.PostAsJsonAsync(path, new CreateCampaignCharacterRequest { Name = name, IsActive = state })
            : await actor.PostAsJsonAsync(path, new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var character = await response.Content.ReadFromJsonAsync<CampaignCharacterResponse>();
        Assert.NotNull(character);
        Assert.Equal($"{path}/{character.Id}", response.Headers.Location?.PathAndQuery);
        return character;
    }

    private static Task<HttpResponseMessage> UpdateCharacterAsync(HttpClient actor, string path, string name, bool isActive) =>
        actor.PutAsJsonAsync(path, new UpdateCampaignCharacterRequest { Name = name, IsActive = isActive });

    private static byte[] Png => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABAQMAAAAl21bKAAAAA1BMVEX/AAAZ4gk3AAAACklEQVQI12NgAAAAAgAB4iG8MwAAAABJRU5ErkJggg==");

    private static async Task<HttpResponseMessage> UploadPictureAsync(HttpClient actor, string path, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "character.png");
        return await actor.PostAsync(path, form);
    }

    private static Task<HttpResponseMessage> SendInvitationAsync(HttpClient sender, long id, long userId) =>
        sender.PostAsJsonAsync($"{Route}/{id}/invitations", new SendCampaignInvitationRequest { UserId = userId });

    private static Task<HttpResponseMessage> RespondAsync(HttpClient recipient, long id, string decision) =>
        recipient.PutAsJsonAsync($"/api/users/me/campaign-invitations/{id}/response",
            new RespondToCampaignInvitationRequest { Decision = decision });

    private static async Task<CampaignInvitationResponse> InviteAsync(HttpClient sender, HttpClient recipient, long id,
        long userId)
    {
        using var send = await SendInvitationAsync(sender, id, userId);
        Assert.Equal(HttpStatusCode.Created, send.StatusCode);
        return Assert.Single((await PendingAsync(recipient)).Items, item => item.CampaignId == id);
    }

    private static async Task<PagedResponse<CampaignInvitationResponse>> PendingAsync(HttpClient recipient,
        string query = "")
    {
        using var response = await recipient.GetAsync(InvitationsRoute + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return Assert.IsType<PagedResponse<CampaignInvitationResponse>>(
            await response.Content.ReadFromJsonAsync<PagedResponse<CampaignInvitationResponse>>());
    }

    private async Task JoinAsync(long campaignId, long userId, bool commit = true)
    {
        await using var scope = Environment.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var campaign = scope.ServiceProvider.GetRequiredService<ICampaignService>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var invitee = await db.Users.SingleAsync(user => user.Id == userId && user.DeletedAt == null);
        invitee.ConcurrencyStamp = Guid.NewGuid().ToString();
        await db.SaveChangesAsync();
        await campaign.JoinAsync(campaignId, userId, _clock.Now, transaction, CancellationToken.None);
        if (commit)
            await transaction.CommitAsync();
    }

    private static Task<HttpResponseMessage> TransferMasterAsync(HttpClient actor, long campaignId, long userId) =>
        actor.PutAsJsonAsync($"{Route}/{campaignId}/master", new TransferCampaignMasterRequest { UserId = userId });

    private static Task<HttpResponseMessage> UpdateStatusAsync(HttpClient actor, long campaignId, string status) =>
        actor.PutAsJsonAsync($"{Route}/{campaignId}/status", new UpdateCampaignStatusRequest { Status = status });

    private async Task<long> AddGameAsync(bool hidden = false)
    {
        var game = new Game
        {
            Name = "Catalog game",
            CreatedAt = DateTime.UnixEpoch,
            DeletedAt = hidden ? DateTime.UnixEpoch.AddDays(1) : null,
        };
        await using var db = Environment.CreateDbContext();
        db.Games.Add(game);
        await db.SaveChangesAsync();
        return game.Id;
    }

    private static async Task<CampaignResponse> CreateAsync(HttpClient client, long gameId, string name, bool isOneshot,
        DateOnly? oneshotSessionDate = null, UpdateCampaignScheduleRequest? schedule = null)
    {
        using var response = await client.PostAsJsonAsync(Route, new CreateCampaignRequest
        {
            Name = name,
            GameId = gameId,
            IsOneshot = isOneshot,
            OneshotSessionDate = oneshotSessionDate,
            Schedule = isOneshot ? null : schedule ?? new UpdateCampaignScheduleRequest { Weekdays = ["Thursday"] },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var campaign = await response.Content.ReadFromJsonAsync<CampaignResponse>();
        Assert.NotNull(campaign);
        Assert.Equal($"{Route}?id={campaign.Id}", response.Headers.Location?.PathAndQuery);
        return campaign;
    }

    private static Task<HttpResponseMessage> UpdateScheduleAsync(HttpClient actor, long id, string[] weekdays,
        DateOnly? start = null) => actor.PutAsJsonAsync($"{Route}/{id}/schedule",
        new UpdateCampaignScheduleRequest { Weekdays = weekdays, TrackingStartDate = start });

    private static Task<HttpResponseMessage> ConvertToRecurringAsync(HttpClient actor, long id, string[] weekdays) =>
        actor.PostAsJsonAsync($"{Route}/{id}/convert-to-recurring", new ConvertCampaignToRecurringRequest { Weekdays = weekdays });

    private async Task GenerateSessionsAsync()
    {
        await using var scope = Environment.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ICampaignService>().GenerateSessionsAsync(CancellationToken.None);
    }

    private static Task<HttpResponseMessage> AssignSessionDateAsync(HttpClient actor, string path, DateOnly? date) =>
        actor.PutAsJsonAsync(path, new AssignCampaignSessionDateRequest { Date = date });

    private static async Task<PagedResponse<CampaignSessionResponse>> ReadSessionsAsync(HttpClient client, long id,
        string query = "")
    {
        using var response = await client.GetAsync($"{Route}/{id}/sessions{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return Assert.IsType<PagedResponse<CampaignSessionResponse>>(
            await response.Content.ReadFromJsonAsync<PagedResponse<CampaignSessionResponse>>());
    }

    private async Task<long[]> RecordSessionsAsync(long campaignId, IEnumerable<DateOnly> dates, bool commit = true)
    {
        await using var scope = Environment.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var campaigns = scope.ServiceProvider.GetRequiredService<ICampaignService>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ids = new List<long>();
        foreach (var date in dates)
            ids.Add(await campaigns.RecordSessionAsync(campaignId, date, transaction, CancellationToken.None));
        if (commit)
            await transaction.CommitAsync();
        return [.. ids];
    }

    private static async Task<PagedResponse<CampaignHistoryItem>> ReadHistoryAsync(HttpClient client, long id,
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
