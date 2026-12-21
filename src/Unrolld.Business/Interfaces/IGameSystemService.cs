using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Creates, changes, deletes, restores, and retrieves game systems.
/// </summary>
public interface IGameSystemService
{
    /// <summary>
    /// Lists game systems by state and case-insensitive name. Recovery requires staff access.
    /// </summary>
    /// <param name="request">The state, name filter, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected game-system page and pagination data.</returns>
    /// <exception cref="Exceptions.AuthorizationException">Recovery access is denied.</exception>
    Task<PagedResponse<GameSystemResponse>> GetAllAsync(GameSystemQueryRequest request, CancellationToken ct = default);

    /// <summary>
    /// Retrieves an active game system by its ID.
    /// </summary>
    /// <param name="id">The game-system ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The active game system, or null when it is deleted or missing.</returns>
    Task<GameSystemResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Creates a game system with a new ID and creation time.
    /// </summary>
    /// <param name="request">The game-system details to store.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The stored game system.</returns>
    Task<GameSystemResponse> CreateAsync(CreateGameSystemRequest request, CancellationToken ct = default);

    /// <summary>
    /// Replaces an active game system's name, description, and cover-image URL.
    /// </summary>
    /// <param name="id">The game-system ID.</param>
    /// <param name="request">The replacement game-system details.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The updated game system, or null when it is deleted or missing.</returns>
    Task<GameSystemResponse?> UpdateAsync(Guid id, UpdateGameSystemRequest request, CancellationToken ct = default);

    /// <summary>
    /// Marks an active game system as deleted without removing its row.
    /// </summary>
    /// <param name="id">The game-system ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>True when marked as deleted; false when already deleted or missing.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Restores a deleted game system. The caller must authorize recovery.
    /// </summary>
    /// <param name="id">The game-system ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>True when restored; false when already active or missing.</returns>
    Task<bool> RestoreAsync(Guid id, CancellationToken ct = default);
}
