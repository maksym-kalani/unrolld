using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;

namespace Unrolld.Business.Tests.Helpers;

public sealed class StoredFileWriteHelperTests
{
    [Theory]
    [InlineData("no-transaction", true)]
    [InlineData("rollback", true)]
    [InlineData("rollback-failure", false)]
    [InlineData("commit", false)]
    [InlineData("serialization", true)]
    public async Task CleanUpFailedWrite_OnTransactionOutcome_RemovesOnlyConfirmedUnreferencedBlob(string outcome, bool removed)
    {
        var files = Substitute.For<IStoredFileService>();
        var blobKey = Guid.NewGuid();
        var transaction = outcome == "no-transaction" ? null : Substitute.For<IDbContextTransaction>();
        if (outcome == "rollback-failure")
            transaction!.RollbackAsync(CancellationToken.None).Returns(Task.FromException(new IOException()));
        Exception failure = outcome == "serialization"
            ? new DbUpdateException("fixture", new PostgresException("fixture", "ERROR", "ERROR", PostgresErrorCodes.SerializationFailure))
            : new InvalidOperationException();

        await StoredFileWriteHelper.CleanUpFailedWriteAsync(files, NullLogger.Instance, blobKey,
            transaction, outcome == "commit", failure);

        files.Received(removed ? 1 : 0).CleanUpBlob(blobKey, null);
        if (transaction is not null)
            await transaction.Received(outcome is "rollback" or "rollback-failure" ? 1 : 0).RollbackAsync(CancellationToken.None);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CleanUpFailedWriteAsync_OnUnconfirmedOutcome_LogsOriginalFailureAndBlob(bool rollbackFails)
    {
        // Arrange
        var files = Substitute.For<IStoredFileService>();
        var logger = Substitute.For<ILogger>();
        var transaction = Substitute.For<IDbContextTransaction>();
        var rollbackError = new IOException("rollback-error");
        if (rollbackFails)
            transaction.RollbackAsync(CancellationToken.None).Returns(Task.FromException(rollbackError));
        var original = new InvalidOperationException("write-error");
        var blobKey = Guid.NewGuid();

        // Act
        await StoredFileWriteHelper.CleanUpFailedWriteAsync(files, logger, blobKey, transaction, !rollbackFails, original);

        // Assert
        files.DidNotReceive().CleanUpBlob(Arg.Any<Guid>(), Arg.Any<Guid?>());
        var calls = logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log)).ToList();
        Assert.Equal(rollbackFails ? 2 : 1, calls.Count);
        var retained = Assert.Single(calls, call => ReferenceEquals(call.GetArguments()[3], original));
        Assert.Equal(LogLevel.Warning, retained.GetArguments()[0]);
        var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(retained.GetArguments()[2]);
        Assert.Contains(state, field => field.Key == "BlobKey" && Equals(field.Value, blobKey));
        if (rollbackFails)
            Assert.Contains(calls, call => ReferenceEquals(call.GetArguments()[3], rollbackError));
        await transaction.Received(rollbackFails ? 1 : 0).RollbackAsync(CancellationToken.None);
    }

    [Fact]
    public async Task CleanUpFailedWriteAsync_OnSerializationAfterCommitAttempt_CleansWithoutRollback()
    {
        // Arrange
        var files = Substitute.For<IStoredFileService>();
        var transaction = Substitute.For<IDbContextTransaction>();
        var blobKey = Guid.NewGuid();
        var error = new DbUpdateException("write", new PostgresException("serialization", "ERROR", "ERROR", PostgresErrorCodes.SerializationFailure));

        // Act
        await StoredFileWriteHelper.CleanUpFailedWriteAsync(files, NullLogger.Instance, blobKey, transaction, true, error);

        // Assert
        files.Received(1).CleanUpBlob(blobKey, null);
        await transaction.DidNotReceive().RollbackAsync(Arg.Any<CancellationToken>());
    }
}
