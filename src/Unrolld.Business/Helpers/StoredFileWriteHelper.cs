using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;
using Unrolld.Business.Interfaces;

namespace Unrolld.Business.Helpers;

internal static class StoredFileWriteHelper
{
    public static bool IsSerializationFailure(Exception error) => error.GetBaseException() is
        PostgresException { SqlState: PostgresErrorCodes.SerializationFailure };

    public static async Task CleanUpFailedWriteAsync(IStoredFileService files, ILogger logger, Guid blobKey,
        IDbContextTransaction? transaction, bool commitAttempted, Exception error)
    {
        if (IsSerializationFailure(error)
            || (!commitAttempted && (transaction is null || await TryRollbackAsync(transaction, logger, blobKey))))
            files.CleanUpBlob(blobKey, null);
        else
            logger.LogWarning(error, "Retained stored file blob {BlobKey} after an unconfirmed write outcome", blobKey);
    }

    private static async Task<bool> TryRollbackAsync(IDbContextTransaction transaction, ILogger logger, Guid blobKey)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not confirm stored file rollback for blob {BlobKey}", blobKey);
            return false;
        }
    }
}
