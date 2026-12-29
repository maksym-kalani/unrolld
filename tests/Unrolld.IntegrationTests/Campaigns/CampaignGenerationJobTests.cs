using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Campaigns;

public sealed class CampaignGenerationJobTests : IntegrationTestBase
{
    private readonly ScheduledJobClock _clock = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly QueryProbe _probe = new();
    private readonly AsyncGate _gate = new();
    private int _attempts;

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.ConfigureServices = services =>
        {
            services.AddSingleton<TimeProvider>(_clock);
            foreach (var job in services.Where(service => service.ServiceType == typeof(IHostedService)
                && service.ImplementationType?.Name is "NotificationCleanupJob" or "YearlyRecapJob").ToArray())
                services.Remove(job);
        };
        _probe.BeforeRead = command => command.Contains("\"TrackingStartDate\" IS NOT NULL", StringComparison.Ordinal)
            && command.Contains("ORDER BY", StringComparison.Ordinal) && Interlocked.Increment(ref _attempts) == 1
                ? _gate.EnterAsync() : Task.CompletedTask;
        Environment.Interceptors.Add(_probe);
    }

    [Fact]
    public async Task Generation_OnTimedOutStartupAttempt_WaitsOneDayAndRefillsTheReserve()
    {
        var timeout = await _clock.NextTimerAsync();
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        await using var db = Environment.CreateDbContext();
        var game = new Game { Name = "Job campaign game", CreatedAt = _clock.GetUtcNow().UtcDateTime };
        db.Games.Add(game);
        await db.SaveChangesAsync();
        using var response = await owner.PostAsJsonAsync("/api/campaigns", new CreateCampaignRequest
        {
            Name = "Daily job",
            GameId = game.Id,
            IsOneshot = false,
            Schedule = new UpdateCampaignScheduleRequest { Weekdays = ["Thursday"] },
        });
        response.EnsureSuccessStatusCode();
        var campaign = Assert.IsType<CampaignResponse>(await response.Content.ReadFromJsonAsync<CampaignResponse>());
        try
        {
            await _gate.Arrived;
            Assert.Equal(TimeSpan.FromSeconds(30), timeout.DueTime);
            timeout.Fire();
            Assert.False(_clock.HasPendingTimer);
            Assert.Equal(1, Volatile.Read(ref _attempts));
        }
        finally
        {
            _gate.Release();
        }

        var delay = await _clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromDays(1), delay.DueTime);
        Assert.Contains(Environment.Logs.Entries, entry => entry.Level == LogLevel.Error
            && entry.Category.EndsWith("CampaignSessionGenerationJob", StringComparison.Ordinal));
        _clock.Advance(TimeSpan.FromDays(1));
        delay.Fire();
        Assert.Equal(TimeSpan.FromSeconds(30), (await _clock.NextTimerAsync()).DueTime);
        Assert.Equal(TimeSpan.FromDays(1), (await _clock.NextTimerAsync()).DueTime);

        var sessions = await owner.GetFromJsonAsync<PagedResponse<CampaignSessionResponse>>($"/api/campaigns/{campaign.Id}/sessions");
        Assert.NotNull(sessions);
        Assert.Equal(4, sessions.TotalCount);
        Assert.Equal(3, sessions.Items.Count(item => item.Status == "Planned"));
        Assert.Equal("Held", sessions.Items[^1].Status);
    }
}
