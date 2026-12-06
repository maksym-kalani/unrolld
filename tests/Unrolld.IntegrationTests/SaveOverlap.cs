using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Unrolld.Data.Entities;

namespace Unrolld.IntegrationTests;

internal sealed class SaveOverlap(string userId)
{
    private readonly ConcurrentDictionary<Guid, byte> _contexts = new();
    private readonly AsyncGate _first = new();
    private readonly TaskCompletionSource _second = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _participants;

    public Task FirstArrived => _first.Arrived;
    public Task SecondArrived => _second.Task.WaitAsync(TimeSpan.FromSeconds(15));
    public int Participants => _participants;

    public async Task BeforeSaveAsync(DbContext db)
    {
        bool relevant = db.ChangeTracker.Entries<AppUser>().Any(x => x.Entity.Id == userId && x.State == EntityState.Modified)
            || db.ChangeTracker.Entries<RefreshToken>().Any(x => x.Entity.UserId == userId && x.State is EntityState.Modified or EntityState.Added);
        if (!relevant || !_contexts.TryAdd(db.ContextId.InstanceId, 0))
            return;
        if (Interlocked.Increment(ref _participants) == 1)
            await _first.EnterAsync();
        else
            _second.TrySetResult();
    }

    public void Release() => _first.Release();
}
