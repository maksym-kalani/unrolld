using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Unrolld.Business.Configuration;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class StoredFileService(AppDbContext db, IFileSystem fileSystem, IOptions<StoredFileSettings> settings,
    ILogger<StoredFileService> logger) : IStoredFileService
{
    private readonly string root = settings.Value.RootPath;

    /// <inheritdoc />
    public async Task<StoredFileContent> StageAsync(StoredFileKind kind, long maxBytes, string fileName,
        string mediaType, Stream content, CancellationToken ct = default)
    {
        var (safeName, verifiedType) = StoredFileValidationHelper.ValidateNameAndType(fileName, mediaType, kind);
        var blobKey = Guid.NewGuid();
        var stagePath = Path.Combine(root, $".{blobKey:N}.staging");
        try
        {
            var size = await WriteBytesAsync(content, stagePath, maxBytes, ct);
            using (var staged = fileSystem.OpenRead(stagePath))
                StoredFileValidationHelper.Validate(staged, verifiedType, size);
            fileSystem.Move(stagePath, BlobPath(blobKey));
            return new StoredFileContent
            {
                BlobKey = blobKey,
                FileName = safeName,
                MediaType = verifiedType,
                Size = size,
            };
        }
        catch
        {
            CleanUpPath(stagePath, blobKey, null);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<(string MediaType, string? DownloadName, Stream Content)?> OpenAsync(long fileId,
        CancellationToken ct = default)
    {
        var evaluationTime = DateTime.UtcNow;
        var query = db.StoredFiles.AsNoTracking().Where(file => file.Id == fileId &&
            (file.Kind == StoredFileKind.Picture
                ? db.VisibleDirectoryUsers(evaluationTime).Any(user => user.ProfilePictureId == file.Id)
                    || db.Games.Any(game => game.LogoId == file.Id || game.ArtworkId == file.Id)
                    || db.Campaigns.Any(campaign => campaign.PictureId == file.Id)
                    || db.CampaignCharacters.Any(character => character.PictureId == file.Id)
                : db.Games.Any(game => game.Id == file.GameId)))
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

    private async Task<long> WriteBytesAsync(Stream content, string path, long max, CancellationToken ct)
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

    /// <inheritdoc />
    public void CleanUpBlob(Guid blobKey, long? fileId) => CleanUpPath(BlobPath(blobKey), blobKey, fileId);

    private string BlobPath(Guid blobKey) => Path.Combine(root, blobKey.ToString("N"));

    private void CleanUpPath(string path, Guid blobKey, long? fileId)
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
