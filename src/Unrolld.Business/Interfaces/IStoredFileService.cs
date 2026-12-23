using Microsoft.EntityFrameworkCore.ChangeTracking;
using Unrolld.Business.Models.StoredFiles;

namespace Unrolld.Business.Interfaces;

/// <summary>Saves, retires, and opens stored files.</summary>
public interface IStoredFileService
{
    /// <summary>Saves a picture with a new ID and updates its parent slot.</summary>
    /// <param name="lockSlot">Loads and locks the slot inside the write transaction.</param>
    /// <param name="uploaderId">The account that supplied the file.</param>
    /// <param name="maxBytes">The maximum number of picture bytes.</param>
    /// <param name="fileName">The supplied file name.</param>
    /// <param name="mediaType">The declared media type.</param>
    /// <param name="content">The picture content.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The new picture ID and whether the slot was empty.</returns>
    Task<(StoredFilePictureResponse Picture, bool Created)> SavePictureAsync(
        Func<CancellationToken, Task<PropertyEntry>> lockSlot, string uploaderId, long maxBytes,
        string fileName, string mediaType, Stream content, CancellationToken ct = default);

    /// <summary>Saves a PDF or replaces it at the same ID.</summary>
    /// <param name="gameSystemId">The parent game system ID.</param>
    /// <param name="fileId">The ID of the PDF to replace, or null to add a PDF.</param>
    /// <param name="prepareParent">Checks the parent and add limit in the transaction.</param>
    /// <param name="uploaderId">The account that supplied the file.</param>
    /// <param name="fileName">The supplied file name.</param>
    /// <param name="mediaType">The declared media type.</param>
    /// <param name="content">The PDF content.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The PDF metadata with the current uploader ID.</returns>
    Task<StoredFileAttachmentResponse> SaveAttachmentAsync(Guid gameSystemId, Guid? fileId,
        Func<CancellationToken, Task> prepareParent, string uploaderId, string fileName, string mediaType,
        Stream content, CancellationToken ct = default);

    /// <summary>Opens a stored file if its parent is visible.</summary>
    /// <param name="fileId">The stored file ID.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The type, optional PDF name, and open stream, or null.</returns>
    Task<(string MediaType, string? DownloadName, Stream Content)?> OpenAsync(Guid fileId,
        CancellationToken ct = default);

    /// <summary>Deletes the picture in a parent slot.</summary>
    /// <param name="lockSlot">Loads and locks the slot inside the delete transaction.</param>
    /// <param name="ct">The cancellation token.</param>
    Task DeletePictureAsync(Func<CancellationToken, Task<PropertyEntry>> lockSlot,
        CancellationToken ct = default);

    /// <summary>Clears a locked slot and marks its picture row for deletion.</summary>
    /// <param name="slot">The tracked picture slot in the caller's transaction.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The keys for cleanup after commit, or null if the slot is empty.</returns>
    Task<(Guid BlobKey, Guid FileId)?> RetirePictureAsync(PropertyEntry slot, CancellationToken ct = default);

    /// <summary>Deletes a PDF from its game system.</summary>
    /// <param name="gameSystemId">The parent game system ID.</param>
    /// <param name="fileId">The PDF ID.</param>
    /// <param name="prepareParent">Checks the parent inside the delete transaction.</param>
    /// <param name="ct">The cancellation token.</param>
    Task DeleteAttachmentAsync(Guid gameSystemId, Guid fileId, Func<CancellationToken, Task> prepareParent,
        CancellationToken ct = default);

    /// <summary>Attempts to delete file bytes after their reference is removed.</summary>
    /// <param name="blobKey">The storage key.</param>
    /// <param name="fileId">The file ID, if a row had been assigned.</param>
    void CleanUpBlob(Guid blobKey, Guid? fileId);
}
