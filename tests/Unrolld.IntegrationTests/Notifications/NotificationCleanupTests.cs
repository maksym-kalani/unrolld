using System.Collections.Concurrent;
using System.Data.Common;
using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Notifications;

public sealed class NotificationCleanupTests : IntegrationTestBase
{
    private readonly CleanupClock _clock = new();
    private readonly CleanupProbe _probe = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.ConfigureServices = services => services.AddSingleton<TimeProvider>(_clock);
        Environment.Interceptors.Add(_probe);
    }

    [Fact]
    public async Task Cleanup_OnTimedOutStartupAttempt_WaitsOneDayAndDeletesOnlyExpiredRows()
    {
        // Arrange
        var firstTimeout = await _clock.NextTimerAsync();
        var owner = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        var now = _clock.GetUtcNow().UtcDateTime;
        var expired = NewNotification(owner.Id, now.AddDays(-30).AddSeconds(1));
        var recent = NewNotification(owner.Id, now);
        var unseen = NewNotification(owner.Id, null);
        await using var db = Environment.CreateDbContext();
        db.Notifications.AddRange(expired, recent, unseen);
        var game = new Game { Id = Guid.NewGuid(), Name = "Catalog game", CreatedAt = now };
        db.Games.Add(game);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        using var created = await client.PostAsJsonAsync("/api/campaigns", new CreateCampaignRequest
        {
            Name = "Campaign",
            GameId = game.Id,
            IsOneshot = false,
        });
        created.EnsureSuccessStatusCode();
        var campaign = await created.Content.ReadFromJsonAsync<CampaignResponse>();
        Assert.NotNull(campaign);
        var historyRoute = $"/api/campaigns/{campaign.Id}/history";
        var historyBefore = await client.GetStringAsync(historyRoute);

        // Act & Assert
        try
        {
            await _probe.FirstAttempt.Arrived;
            Assert.Equal(TimeSpan.FromSeconds(30), firstTimeout.DueTime);
            Assert.Contains(expired.Id, await ReadAllIdsAsync(client));
            firstTimeout.Fire();
            await _probe.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(_clock.HasPendingTimer);
            Assert.Equal(1, _probe.Attempts);
        }
        finally
        {
            _probe.FirstAttempt.Release();
        }

        var delay = await _clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromDays(1), delay.DueTime);
        Assert.Contains(Environment.Logs.Entries, entry => entry.Level == LogLevel.Error
            && entry.Category.EndsWith("NotificationCleanupJob", StringComparison.Ordinal));
        Assert.Equal(1, _probe.Attempts);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.DoesNotContain(expired.Id, await ReadAllIdsAsync(client));
        Assert.True(await db.Notifications.AnyAsync(item => item.Id == expired.Id));
        _clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        delay.Fire();
        Assert.Equal(TimeSpan.FromSeconds(30), (await _clock.NextTimerAsync()).DueTime);
        var nextDelay = await _clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromDays(1), nextDelay.DueTime);
        Assert.Equal(2, _probe.Attempts);
        Assert.Equal(2, _probe.Contexts.Distinct().Count());
        Assert.False(await db.Notifications.AnyAsync(item => item.Id == expired.Id));
        Assert.Equal(2, await db.Notifications.CountAsync());
        Assert.Equal(historyBefore, await client.GetStringAsync(historyRoute));

        await Environment.RestartAsync();
        Assert.True(nextDelay.IsDisposed);
        await _clock.NextTimerAsync();
        await _clock.NextTimerAsync();
        Assert.Equal(3, _probe.Attempts);
        Assert.Equal(2, await db.Notifications.CountAsync());
    }

    private static Notification NewNotification(string owner, DateTime? seenAt) => new()
    {
        Id = Guid.NewGuid(),
        RecipientId = owner,
        Title = "Title",
        Description = "Description",
        Kind = NotificationKind.NewFollower,
        ActorUserId = "actor-id",
        CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        SeenAt = seenAt,
    };

    private static async Task<IEnumerable<Guid>> ReadAllIdsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<PagedResponse<NotificationResponse>>("/api/notifications?filter=all"))!
        .Items.Select(item => item.Id);

    private sealed class CleanupProbe : DbCommandInterceptor
    {
        private int _attempts;

        public AsyncGate FirstAttempt { get; } = new();
        public TaskCompletionSource CancellationObserved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Attempts => Volatile.Read(ref _attempts);
        public ConcurrentQueue<DbContextId> Contexts { get; } = new();

        /// <inheritdoc />
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.StartsWith("DELETE FROM \"Notifications\"", StringComparison.Ordinal))
                return result;

            Contexts.Enqueue(eventData.Context!.ContextId);
            if (Interlocked.Increment(ref _attempts) == 1)
            {
                using var registration = cancellationToken.Register(() => CancellationObserved.TrySetResult());
                await FirstAttempt.EnterAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return result;
        }
    }

    private sealed class CleanupClock : TimeProvider
    {
        private static readonly DateTimeOffset Epoch = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        private readonly Channel<ScheduledTimer> _timers = Channel.CreateUnbounded<ScheduledTimer>();
        private long _offset;

        public bool HasPendingTimer => _timers.Reader.TryPeek(out _);

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Epoch.AddTicks(Interlocked.Read(ref _offset));

        /// <inheritdoc />
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ScheduledTimer(callback, state, dueTime);
            _timers.Writer.TryWrite(timer);
            return timer;
        }

        public void Advance(TimeSpan duration) => Interlocked.Add(ref _offset, duration.Ticks);

        public async Task<ScheduledTimer> NextTimerAsync()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            return await _timers.Reader.ReadAsync(timeout.Token);
        }
    }

    private sealed class ScheduledTimer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
    {
        private int _disposed;

        public TimeSpan DueTime { get; } = dueTime;
        public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        public void Fire()
        {
            Assert.False(IsDisposed);
            callback(state);
        }

        /// <inheritdoc />
        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

        /// <inheritdoc />
        public void Dispose() => Interlocked.Exchange(ref _disposed, 1);

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
