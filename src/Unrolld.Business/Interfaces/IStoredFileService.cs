using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Interfaces;

/// <summary>Stages file bytes, opens visible files, and removes obsolete blobs.</summary>
public interface IStoredFileService
{
    /// <summary>Validates and publishes bytes without changing database metadata.</summary>
    /// <param name="kind">The accepted file category.</param>
    /// <param name="maxBytes">The maximum number of file bytes.</param>
    /// <param name="fileName">The supplied file name.</param>
    /// <param name="mediaType">The declared media type.</param>
    /// <param name="content">The file content.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Verified blob metadata whose database outcome the caller must manage.</returns>
    Task<StoredFileContent> StageAsync(StoredFileKind kind, long maxBytes, string fileName,
        string mediaType, Stream content, CancellationToken ct = default);

    /// <summary>Opens a stored file if its parent is visible.</summary>
    /// <param name="fileId">The stored file ID.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The type, optional PDF name, and open stream, or null.</returns>
    Task<(string MediaType, string? DownloadName, Stream Content)?> OpenAsync(Guid fileId,
        CancellationToken ct = default);

    /// <summary>Attempts to delete file bytes after their reference is removed.</summary>
    /// <param name="blobKey">The storage key.</param>
    /// <param name="fileId">The file ID, if a row had been assigned.</param>
    void CleanUpBlob(Guid blobKey, Guid? fileId);
}
