using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Unrolld.IntegrationTests;

internal sealed class SaveProbe : SaveChangesInterceptor
{
    public Func<DbContext, Task>? BeforeSave { get; set; }

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (BeforeSave is { } callback && eventData.Context is { } context)
            await callback(context);
        return result;
    }
}

internal sealed class QueryProbe : DbCommandInterceptor
{
    public Func<string, Task>? BeforeRead { get; set; }
    public Func<DbCommand, Task>? BeforeCommand { get; set; }
    public int Reads => _reads;
    private int _reads;

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _reads);
        if (BeforeCommand is { } commandCallback)
            await commandCallback(command);
        if (BeforeRead is { } callback)
            await callback(command.CommandText);
        return result;
    }
}

internal sealed class CommitProbe : DbTransactionInterceptor
{
    private int _startedTransactions;
    private int _commitAttempts;

    public bool Fail { get; set; }
    public Exception? AfterCommitFailure { get; set; }
    public Func<Task>? BeforeCommit { get; set; }
    public Func<Task>? BeforeStart { get; set; }
    public int StartedTransactions => _startedTransactions;
    public int CommitAttempts => _commitAttempts;

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result,
        CancellationToken cancellationToken = default)
    {
        if (BeforeStart is { } callback)
            await callback();
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection, TransactionEndEventData eventData, DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _startedTransactions);
        return ValueTask.FromResult(result);
    }

    /// <inheritdoc />
    public override Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData,
        CancellationToken cancellationToken = default) => AfterCommitFailure is { } failure
            ? Task.FromException(failure) : Task.CompletedTask;

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _commitAttempts);
        if (BeforeCommit is { } callback)
            await callback();
        if (Fail)
            throw new InvalidOperationException("injected-commit-failure");
        return result;
    }
}

internal sealed class AsyncGate(int participants = 1)
{
    private readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _remaining = participants;

    public Task Arrived => _arrived.Task.WaitAsync(TimeSpan.FromSeconds(15));

    public async Task EnterAsync()
    {
        if (Interlocked.Decrement(ref _remaining) == 0)
            _arrived.TrySetResult();
        await _release.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    public void Release() => _release.TrySetResult();
}
