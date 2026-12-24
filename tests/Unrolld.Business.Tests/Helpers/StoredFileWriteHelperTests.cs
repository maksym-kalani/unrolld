using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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
}
