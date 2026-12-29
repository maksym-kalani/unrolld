using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class UserProfileStatisticsTests : IntegrationTestBase
{
    private const string Campaigns = "/api/campaigns";
    private static readonly DateOnly FirstDate = new(2026, 1, 1);
    private readonly StatisticsClock _clock = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.ConfigureServices = services =>
    {
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton(DateTimeZoneProviders.Tzdb["America/New_York"]);
    };

    [Fact]
    public async Task GetProfileStatistics_OnVisibleProfileWithoutCredit_ReturnsFourZerosOnlyToPermittedReaders()
    {
        // Arrange
        var account = await Environment.CreateActorAsync("User");
        var path = $"/api/users/{account.Id}/statistics";
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(account));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var anonymous = Environment.CreateClient();
        using var noRole = await Environment.CreateRoleClientAsync(string.Empty);

        // Act
        using var ownerRead = await owner.GetAsync(path);
        using var readerRead = await reader.GetAsync(path);
        using var anonymousRead = await anonymous.GetAsync(path);
        using var noRoleRead = await noRole.GetAsync(path);
        using var invalidRead = await reader.GetAsync("/api/users/0/statistics");
        using var profile = await reader.GetFromJsonAsync<JsonDocument>($"/api/users/{account.Id}");

        // Assert
        foreach (var read in new[] { ownerRead, readerRead })
        {
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            Assert.True(read.Headers.CacheControl?.NoStore);
            using var json = await read.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.NotNull(json);
            var fields = json.RootElement.EnumerateObject().OrderBy(field => field.Name, StringComparer.Ordinal).ToArray();
            Assert.Equal(["campaignCount", "gameCount", "masterSessionCount", "playerSessionCount"],
                fields.Select(field => field.Name));
            Assert.All(fields, field => Assert.Equal(0L, field.Value.GetInt64()));
        }
        await HttpAssert.ProblemAsync(anonymousRead, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(noRoleRead, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(invalidRead, HttpStatusCode.BadRequest);
        Assert.NotNull(profile);
        Assert.False(profile.RootElement.TryGetProperty("statistics", out _));
    }

    [Fact]
    public async Task GetProfileStatistics_OnUnavailableProfiles_ReturnsTheSameNotFoundForStaff()
    {
        // Arrange
        var banned = await Environment.CreateActorAsync("User");
        var deleted = await Environment.CreateActorAsync("User");
        await using (var db = Environment.CreateDbContext())
        {
            var now = DateTime.UtcNow;
            db.UserBans.Add(new UserBan { UserId = banned.Id, BannedAt = now, BannedUntil = now.AddDays(1), Reason = "test" });
            var account = await db.Users.SingleAsync(user => user.Id == deleted.Id);
            account.DeletedAt = now;
            await db.SaveChangesAsync();
        }
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");

        // Act
        using var missing = await staff.GetAsync($"/api/users/{long.MaxValue}/statistics");
        using var bannedRead = await staff.GetAsync($"/api/users/{banned.Id}/statistics");
        using var deletedRead = await staff.GetAsync($"/api/users/{deleted.Id}/statistics");

        // Assert
        foreach (var response in new[] { missing, bannedRead, deletedRead })
            await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetProfileStatistics_OnHistoricalPlay_CountsRolesAndDistinctGamesAcrossCampaigns()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var successor = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(target));
        using var other = Environment.CreateBearerClient(await Environment.LoginAsync(successor));
        var game = await AddGameAsync();
        var recurring = await CreateCampaignAsync(owner, game);
        var oneshot = await CreateCampaignAsync(owner, game, oneshot: true, date: FirstDate);
        await CreateCampaignAsync(owner, game, oneshot: true);
        var otherGame = await AddGameAsync();
        await CreateCampaignAsync(owner, otherGame, oneshot: true, date: FirstDate);
        await CreateCampaignAsync(other, otherGame, oneshot: true, date: FirstDate);
        await using (var db = Environment.CreateDbContext())
        {
            db.CampaignSessions.AddRange(Enumerable.Range(1, 5)
                .Select(offset => new CampaignSession { CampaignId = recurring, Date = FirstDate.AddDays(offset) }));
            await db.SaveChangesAsync();
        }

        _clock.Now = _clock.Now.AddDays(1);
        await JoinAsync(owner, other, recurring, successor.Id);
        using var transfer = await owner.PutAsJsonAsync($"{Campaigns}/{recurring}/master",
            new TransferCampaignMasterRequest { UserId = successor.Id });
        transfer.EnsureSuccessStatusCode();
        using var leave = await owner.DeleteAsync($"{Campaigns}/{recurring}/participation");
        leave.EnsureSuccessStatusCode();
        _clock.Now = _clock.Now.AddDays(2);
        await JoinAsync(other, owner, recurring, target.Id);
        await SetStatusAsync(other, recurring, "Paused");
        _clock.Now = _clock.Now.AddDays(2);
        await SetStatusAsync(other, recurring, "Ongoing");
        _clock.Now = _clock.Now.AddDays(2);

        // Act
        var before = await ReadCountsAsync(other, target.Id);
        using var converted = await owner.PostAsJsonAsync($"{Campaigns}/{oneshot}/convert-to-recurring",
            new ConvertCampaignToRecurringRequest { Weekdays = ["Thursday"] });
        converted.EnsureSuccessStatusCode();
        await using (var db = Environment.CreateDbContext())
        {
            var catalogGame = await db.Games.SingleAsync(item => item.Id == game);
            catalogGame.DeletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        var after = await ReadCountsAsync(owner, target.Id);

        // Assert
        Assert.Equal((3L, 3L, 2L, 3L), before);
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task GetProfileStatistics_OnAttendanceAndCancellationCorrections_UpdatesTheAffectedCounts()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        var id = await CreateCampaignAsync(owner, await AddGameAsync());
        _clock.Now = _clock.Now.AddDays(1);
        await using var db = Environment.CreateDbContext();
        var session = await db.CampaignSessions.SingleAsync(item => item.CampaignId == id && item.Date == FirstDate);
        var path = $"{Campaigns}/{id}/sessions/{session.Id}";
        var absence = $"{path}/absences/{actor.Id}";
        var cancellation = $"{path}/cancellation";

        // Act & Assert
        Assert.Equal((1L, 0L, 1L, 1L), await ReadCountsAsync(owner, actor.Id));
        using var mark = await owner.PutAsync(absence, null);
        mark.EnsureSuccessStatusCode();
        Assert.Equal((0L, 0L, 0L, 0L), await ReadCountsAsync(owner, actor.Id));
        using var clear = await owner.DeleteAsync(absence);
        clear.EnsureSuccessStatusCode();
        Assert.Equal((1L, 0L, 1L, 1L), await ReadCountsAsync(owner, actor.Id));
        using var cancel = await owner.PutAsync(cancellation, null);
        cancel.EnsureSuccessStatusCode();
        Assert.Equal((0L, 0L, 0L, 0L), await ReadCountsAsync(owner, actor.Id));
        using var restore = await owner.DeleteAsync(cancellation);
        restore.EnsureSuccessStatusCode();
        Assert.Equal((1L, 0L, 1L, 1L), await ReadCountsAsync(owner, actor.Id));
        using var remove = await owner.DeleteAsync(path);
        remove.EnsureSuccessStatusCode();
        Assert.Equal((0L, 0L, 0L, 0L), await ReadCountsAsync(owner, actor.Id));
    }

    private async Task<long> AddGameAsync()
    {
        await using var db = Environment.CreateDbContext();
        var game = new Game { Name = "Catalog game", CreatedAt = DateTime.UnixEpoch };
        db.Games.Add(game);
        await db.SaveChangesAsync();
        return game.Id;
    }

    private static async Task<long> CreateCampaignAsync(HttpClient client, long gameId, bool oneshot = false, DateOnly? date = null)
    {
        using var response = await client.PostAsJsonAsync(Campaigns, new CreateCampaignRequest
        {
            Name = "Campaign",
            GameId = gameId,
            IsOneshot = oneshot,
            OneshotSessionDate = date,
            Schedule = oneshot ? null : new UpdateCampaignScheduleRequest { Weekdays = ["Thursday"] },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return Assert.IsType<CampaignResponse>(await response.Content.ReadFromJsonAsync<CampaignResponse>()).Id;
    }

    private static async Task JoinAsync(HttpClient sender, HttpClient recipient, long campaignId, long userId)
    {
        using var send = await sender.PostAsJsonAsync($"{Campaigns}/{campaignId}/invitations",
            new SendCampaignInvitationRequest { UserId = userId });
        send.EnsureSuccessStatusCode();
        var invitations = await recipient.GetFromJsonAsync<PagedResponse<CampaignInvitationResponse>>(
            "/api/users/me/invitations?status=Pending");
        Assert.NotNull(invitations);
        var pending = Assert.Single(invitations.Items, invitation => invitation.CampaignId == campaignId);
        using var accept = await recipient.PutAsJsonAsync($"/api/users/me/campaign-invitations/{pending.Id}/response",
            new RespondToCampaignInvitationRequest { Decision = "accept" });
        accept.EnsureSuccessStatusCode();
    }

    private static async Task SetStatusAsync(HttpClient client, long id, string status)
    {
        using var response = await client.PutAsJsonAsync($"{Campaigns}/{id}/status",
            new UpdateCampaignStatusRequest { Status = status });
        response.EnsureSuccessStatusCode();
    }

    private static async Task<(long Master, long Player, long Games, long Campaigns)> ReadCountsAsync(HttpClient client, long id)
    {
        var counts = await client.GetFromJsonAsync<UserProfileStatisticsResponse>($"/api/users/{id}/statistics");
        Assert.NotNull(counts);
        return (counts.MasterSessionCount, counts.PlayerSessionCount, counts.GameCount, counts.CampaignCount);
    }

    private sealed class StatisticsClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 2, 1, 30, 0, TimeSpan.Zero);

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
