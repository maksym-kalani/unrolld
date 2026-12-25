using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Game;
using Unrolld.Business.Models.StoredFiles;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Creates, changes, deletes, restores, and retrieves games.
/// </summary>
public interface IGameService
{
    /// <summary>
    /// Lists games by state, name, and exact tags. Recovery requires staff access.
    /// </summary>
    /// <param name="request">The state, filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected game page and pagination data.</returns>
    /// <exception cref="Exceptions.AuthorizationException">Recovery access is denied.</exception>
    Task<PagedResponse<GameResponse>> QueryAsync(GameQueryRequest request, CancellationToken ct = default);

    /// <summary>
    /// Retrieves active game detail and visible PDF metadata.
    /// </summary>
    /// <param name="id">The game ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The active game, or null when it is deleted or missing.</returns>
    Task<GameDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Creates a game with a new ID and creation time.
    /// </summary>
    /// <param name="request">The game details to store.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The stored game.</returns>
    Task<GameResponse> CreateAsync(CreateGameRequest request, CancellationToken ct = default);

    /// <summary>
    /// Replaces an active game's name, description, and links without changing its tags.
    /// </summary>
    /// <param name="id">The game ID.</param>
    /// <param name="request">The replacement game details.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The updated game, or null when it is deleted or missing.</returns>
    Task<GameResponse?> UpdateAsync(Guid id, UpdateGameRequest request, CancellationToken ct = default);

    /// <summary>Adds one exact tag value to an active game.</summary>
    /// <param name="id">The game ID.</param>
    /// <param name="request">The tag to add.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <exception cref="Exceptions.NotFoundException">The system is not active.</exception>
    Task AddTagAsync(Guid id, GameTagRequest request, CancellationToken ct = default);

    /// <summary>Removes a tag by exact value. Does nothing if the system has no such tag.</summary>
    /// <param name="id">The game ID.</param>
    /// <param name="request">The tag to remove.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <exception cref="Exceptions.NotFoundException">The system is not active.</exception>
    Task RemoveTagAsync(Guid id, GameTagRequest request, CancellationToken ct = default);

    /// <summary>
    /// Marks an active game as deleted without removing its row.
    /// </summary>
    /// <param name="id">The game ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>True when marked as deleted; false when already deleted or missing.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Restores a deleted game. The caller must authorize recovery.
    /// </summary>
    /// <param name="id">The game ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>True when restored; false when already active or missing.</returns>
    Task<bool> RestoreAsync(Guid id, CancellationToken ct = default);

    /// <summary>Sets a catalog picture with a new ID.</summary>
    /// <param name="gameId">The active game ID.</param>
    /// <param name="slot">The catalog picture slot.</param>
    /// <param name="fileName">The supplied file name.</param>
    /// <param name="mediaType">The declared media type.</param>
    /// <param name="content">The picture content.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The new picture ID and whether the slot was empty.</returns>
    Task<(StoredFilePictureResponse Picture, bool Created)> SetCatalogPictureAsync(Guid gameId,
        StoredFileCatalogPictureSlot slot, string fileName, string mediaType, Stream content,
        CancellationToken ct = default);

    /// <summary>Removes a catalog picture from its slot.</summary>
    /// <param name="gameId">The active game ID.</param>
    /// <param name="slot">The catalog picture slot.</param>
    /// <param name="ct">The cancellation token.</param>
    Task RemoveCatalogPictureAsync(Guid gameId, StoredFileCatalogPictureSlot slot,
        CancellationToken ct = default);

    /// <summary>Adds a PDF up to the catalog limit or replaces it at the same ID.</summary>
    /// <param name="gameId">The active game ID.</param>
    /// <param name="fileId">The ID of the PDF to replace, or null to add a PDF.</param>
    /// <param name="fileName">The supplied file name.</param>
    /// <param name="mediaType">The declared media type.</param>
    /// <param name="content">The PDF content.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The PDF metadata with the current uploader ID.</returns>
    Task<StoredFileAttachmentResponse> WriteAttachmentAsync(Guid gameId, Guid? fileId,
        string fileName, string mediaType, Stream content, CancellationToken ct = default);

    /// <summary>Removes a PDF from its active game.</summary>
    /// <param name="gameId">The active game ID.</param>
    /// <param name="fileId">The PDF ID.</param>
    /// <param name="ct">The cancellation token.</param>
    Task RemoveAttachmentAsync(Guid gameId, Guid fileId, CancellationToken ct = default);
}
