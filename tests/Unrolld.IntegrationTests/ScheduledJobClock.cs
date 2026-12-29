using System.Threading.Channels;
using Xunit;

namespace Unrolld.IntegrationTests;

internal sealed class ScheduledJobClock(DateTimeOffset epoch) : TimeProvider
{
    private readonly Channel<ScheduledTimer> _timers = Channel.CreateUnbounded<ScheduledTimer>();
    private long _offset;

    public bool HasPendingTimer => _timers.Reader.TryPeek(out _);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => epoch.AddTicks(Interlocked.Read(ref _offset));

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

    internal sealed class ScheduledTimer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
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
