using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Business.Models.Users;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Lists accounts and removes account access and identity data.
/// </summary>
public interface IUsersService
{
    /// <summary>
    /// Lists visible accounts using username search and public paging controls.
    /// Returns the account details allowed in ordinary discovery.
    /// </summary>
    /// <param name="request">The account ID, search, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected account page and pagination data.</returns>
    Task<PagedResponse<UserResponse>> QueryAsync(UserQueryRequest request, CancellationToken ct = default);

    /// <summary>Gets the visible profile for an account.</summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The visible profile or null when it is unavailable.</returns>
    Task<UserProfileResponse?> GetProfileAsync(string id, CancellationToken ct = default);

    /// <summary>Replaces all profile links for the target account.</summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="request">The complete replacement link list.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The ordered saved links.</returns>
    Task<IReadOnlyList<UserProfileLinkResponse>> ReplaceProfileLinksAsync(string id,
        ReplaceUserProfileLinksRequest request, CancellationToken ct = default);

    /// <summary>Adds one active game system to the authenticated account's favorites.</summary>
    /// <param name="request">The game system to add.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task AddFavoriteGameSystemAsync(AddUserFavoriteGameSystemRequest request, CancellationToken ct = default);

    /// <summary>Removes one active game system from the authenticated account's favorites.</summary>
    /// <param name="gameSystemId">The game system to remove.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task RemoveFavoriteGameSystemAsync(Guid gameSystemId, CancellationToken ct = default);

    /// <summary>
    /// Lists account details for staff using staff filters and paging controls.
    /// </summary>
    /// <param name="request">The staff filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected account page and pagination data.</returns>
    Task<PagedResponse<StaffUserResponse>> QueryStaffAsync(StaffUserQueryRequest request, CancellationToken ct = default);

    /// <summary>Sets the authenticated account's profile picture with a new ID.</summary>
    /// <param name="fileName">The supplied file name.</param>
    /// <param name="mediaType">The declared media type.</param>
    /// <param name="content">The picture content.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The new picture ID and whether the slot was empty.</returns>
    Task<(StoredFilePictureResponse Picture, bool Created)> SetProfilePictureAsync(string fileName,
        string mediaType, Stream content, CancellationToken ct = default);

    /// <summary>Removes the authenticated account's profile picture.</summary>
    /// <param name="ct">The cancellation token.</param>
    Task RemoveProfilePictureAsync(CancellationToken ct = default);

    /// <summary>
    /// Marks another account as deleted and replaces its identity details.
    /// Removes roles, password, and favorites, and revokes active refresh tokens.
    /// Rejects self-deletion and repeat deletion.
    /// </summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes when account deletion is committed.</returns>
    Task DeleteAsync(string id, CancellationToken ct = default);
}
