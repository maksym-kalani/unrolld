using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Unrolld.Business.Configuration;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class StoredFileService(AppDbContext db, IFileSystem fileSystem, IOptions<StoredFileSettings> settings,
    ILogger<StoredFileService> logger) : IStoredFileService
{
    private readonly string root = settings.Value.RootPath;

    /// <inheritdoc />
    public async Task<(StoredFilePictureResponse Picture, bool Created)> SavePictureAsync(
        Func<CancellationToken, Task<PropertyEntry>> lockSlot, string uploaderId, long maxBytes,
        string fileName, string mediaType, Stream content, CancellationToken ct = default)
    {
        var (file, created) = await WriteAsync(null, null, lockSlot, null, StoredFileKind.Picture,
            maxBytes, uploaderId, fileName, mediaType, content, ct);
        return (new StoredFilePictureResponse { Id = file.Id }, created);
    }

    /// <inheritdoc />
    public async Task<StoredFileAttachmentResponse> SaveAttachmentAsync(Guid gameSystemId, Guid? fileId,
        Func<CancellationToken, Task> prepareParent, string uploaderId, string fileName, string mediaType,
        Stream content, CancellationToken ct = default)
    {
        var (file, _) = await WriteAsync(gameSystemId, fileId, null, prepareParent, StoredFileKind.Attachment,
            StoredFileLimits.AttachmentBytes, uploaderId, fileName, mediaType, content, ct);
        return file.ToAttachmentResponse();
    }

    /// <inheritdoc />
    public async Task<(string MediaType, string? DownloadName, Stream Content)?> OpenAsync(Guid fileId,
        CancellationToken ct = default)
    {
        var evaluationTime = DateTime.UtcNow;
        var query = db.StoredFiles.AsNoTracking().Where(file => file.Id == fileId &&
            (file.Kind == StoredFileKind.Picture
                ? db.VisibleDirectoryUsers(evaluationTime).Any(user => user.ProfilePictureId == file.Id)
                    || db.GameSystems.Any(system => system.LogoId == file.Id || system.ArtworkId == file.Id)
                : db.GameSystems.Any(system => system.Id == file.GameSystemId)))
            .Select(file => new
            {
                file.BlobKey,
                file.MediaType,
                DownloadName = file.Kind == StoredFileKind.Attachment ? file.FileName : null,
            });

        Guid? failedBlob = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var file = await query.SingleOrDefaultAsync(ct);
            if (file is null)
                return null;
            if (file.BlobKey == failedBlob)
                break;

            try
            {
                return (file.MediaType, file.DownloadName, fileSystem.OpenRead(BlobPath(file.BlobKey)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failedBlob = file.BlobKey;
            }
        }

        logger.LogError("Could not open the blob for stored file {FileId}", fileId);
        throw new IOException(StringConstants.InternalError);
    }

    /// <inheritdoc />
    public async Task DeletePictureAsync(Func<CancellationToken, Task<PropertyEntry>> lockSlot,
        CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var slot = await lockSlot(ct);
        var picture = await RetirePictureAsync(slot, ct)
            ?? throw new NotFoundException(StringConstants.StoredFileNotFound);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        CleanUpBlob(picture.BlobKey, picture.FileId);
    }

    /// <inheritdoc />
    public async Task<(Guid BlobKey, Guid FileId)?> RetirePictureAsync(PropertyEntry slot, CancellationToken ct = default)
    {
        if (slot.CurrentValue is not Guid pictureId)
            return null;
        var picture = await FindPictureAsync(pictureId, ct);
        slot.CurrentValue = null;
        db.StoredFiles.Remove(picture);
        return (picture.BlobKey, picture.Id);
    }

    /// <inheritdoc />
    public async Task DeleteAttachmentAsync(Guid gameSystemId, Guid fileId, Func<CancellationToken, Task> prepareParent,
        CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await prepareParent(ct);
        var file = await FindAttachmentAsync(gameSystemId, fileId, ct);
        db.StoredFiles.Remove(file);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        CleanUpBlob(file.BlobKey, file.Id);
    }

    private async Task<(StoredFile File, bool Created)> WriteAsync(Guid? gameSystemId, Guid? replaceId,
        Func<CancellationToken, Task<PropertyEntry>>? lockSlot, Func<CancellationToken, Task>? prepareParent,
        StoredFileKind kind, long fileLimit, string uploaderId, string originalName, string mediaType, Stream content,
        CancellationToken ct)
    {
        var (safeName, verifiedType) = StoredFileValidationHelper.ValidateNameAndType(originalName, mediaType, kind);
        var newBlob = Guid.NewGuid();
        var stagePath = Path.Combine(root, $".{newBlob:N}.staging");
        var blobPath = BlobPath(newBlob);
        var moved = false;
        var commitAttempted = false;
        IDbContextTransaction? transaction = null;
        try
        {
            var size = await StageAsync(content, stagePath, fileLimit, ct);
            using (var staged = fileSystem.OpenRead(stagePath))
                StoredFileValidationHelper.Validate(staged, verifiedType, size);
            fileSystem.Move(stagePath, blobPath);
            moved = true;

            var addingAttachment = kind == StoredFileKind.Attachment && replaceId is null;
            transaction = await db.Database.BeginTransactionAsync(
                addingAttachment ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted, ct);
            var pictureSlot = lockSlot is null ? null : await lockSlot(ct);
            if (prepareParent is not null)
                await prepareParent(ct);
            StoredFile? prior = null;
            if (pictureSlot?.CurrentValue is Guid pictureId)
                prior = await FindPictureAsync(pictureId, ct);
            if (gameSystemId is { } systemId && replaceId is { } attachmentId)
                prior = await FindAttachmentAsync(systemId, attachmentId, ct);

            var oldBlob = prior?.BlobKey;
            var file = replaceId is not null ? prior! : new StoredFile
            {
                Id = Guid.NewGuid(),
                Kind = kind,
                GameSystemId = gameSystemId,
                CreatedAt = DateTime.UtcNow,
            };
            file.BlobKey = newBlob;
            file.UploaderId = uploaderId;
            file.FileName = safeName;
            file.MediaType = verifiedType;
            file.Size = size;
            if (replaceId is null)
                db.StoredFiles.Add(file);
            if (pictureSlot is not null)
            {
                pictureSlot.CurrentValue = file.Id;
                if (prior is not null)
                    db.StoredFiles.Remove(prior);
            }

            await db.SaveChangesAsync(ct);
            commitAttempted = true;
            await transaction.CommitAsync(ct);
            if (oldBlob is { } old)
                CleanUpBlob(old, prior!.Id);
            return (file, prior is null);
        }
        catch (Exception ex)
        {
            var serializationFailure = ex.GetBaseException() is
                PostgresException { SqlState: PostgresErrorCodes.SerializationFailure };
            if (!moved)
                CleanUpPath(stagePath, newBlob, null);
            else if (serializationFailure || (!commitAttempted && (transaction is null || await TryRollbackAsync(transaction, newBlob))))
                CleanUpBlob(newBlob, null);
            else
                logger.LogWarning(ex, "Retained stored file blob {BlobKey} after an unconfirmed write outcome", newBlob);

            if (serializationFailure)
                throw new ConflictException(StringConstants.StoredFileChangedConcurrently);
            throw;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
    }

    private Task<StoredFile> FindPictureAsync(Guid pictureId, CancellationToken ct) =>
        db.StoredFiles.SingleAsync(x => x.Id == pictureId && x.Kind == StoredFileKind.Picture, ct);

    private async Task<StoredFile> FindAttachmentAsync(Guid systemId, Guid fileId, CancellationToken ct) =>
        await db.StoredFiles.SingleOrDefaultAsync(x => x.Id == fileId && x.Kind == StoredFileKind.Attachment
            && x.GameSystemId == systemId, ct) ?? throw new NotFoundException(StringConstants.StoredFileNotFound);

    private async Task<long> StageAsync(Stream content, string path, long max, CancellationToken ct)
    {
        await using var output = fileSystem.CreateNew(path);
        var buffer = new byte[81920];
        long size = 0;
        while (true)
        {
            var read = await content.ReadAsync(buffer, ct);
            if (read == 0) break;
            size += read;
            if (size > max) throw new BusinessValidationException(StringConstants.StoredFileTooLarge);
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        if (size == 0) throw new BusinessValidationException(StringConstants.EmptyStoredFile);
        await fileSystem.FlushToDiskAsync(output, ct);
        return size;
    }

    private async Task<bool> TryRollbackAsync(IDbContextTransaction transaction, Guid blobKey)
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

    /// <inheritdoc />
    public void CleanUpBlob(Guid blobKey, Guid? fileId) => CleanUpPath(BlobPath(blobKey), blobKey, fileId);

    private string BlobPath(Guid blobKey) => Path.Combine(root, blobKey.ToString("N"));

    private void CleanUpPath(string path, Guid blobKey, Guid? fileId)
    {
        string errorType;
        try
        {
            fileSystem.Delete(path);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errorType = ex.GetType().Name;
        }
        logger.LogWarning("Could not clean blob {BlobKey} for file {FileId}: {ErrorType}", blobKey, fileId, errorType);
    }
}
