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
    /// Lists visible accounts using ordinary directory filters and paging controls.
    /// </summary>
    /// <param name="request">The directory filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected account page and pagination data.</returns>
    Task<PagedResponse<UserResponse>> QueryAsync(UserQueryRequest request, CancellationToken ct = default);

    /// <summary>Gets the visible profile for an account.</summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The visible profile or null when it is unavailable.</returns>
    Task<UserProfileResponse?> GetProfileAsync(long id, CancellationToken ct = default);

    /// <summary>Gets all-time play counts for a visible profile.</summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The play counts or null when the profile is unavailable.</returns>
    Task<UserProfileStatisticsResponse?> GetProfileStatisticsAsync(long id, CancellationToken ct = default);

    /// <summary>Replaces all profile links for the target account.</summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="request">The complete replacement link list.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The ordered saved links.</returns>
    Task<IReadOnlyList<UserProfileLinkResponse>> ReplaceProfileLinksAsync(long id,
        ReplaceUserProfileLinksRequest request, CancellationToken ct = default);

    /// <summary>Adds one active game to the authenticated account's favorites.</summary>
    /// <param name="request">The game to add.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task AddFavoriteGameAsync(AddUserFavoriteGameRequest request, CancellationToken ct = default);

    /// <summary>Removes one active game from the authenticated account's favorites.</summary>
    /// <param name="gameId">The game to remove.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task RemoveFavoriteGameAsync(long gameId, CancellationToken ct = default);

    /// <summary>Adds one active game to the authenticated account's wishlist.</summary>
    /// <param name="request">The game to add.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task AddWishlistGameAsync(AddUserWishlistGameRequest request, CancellationToken ct = default);

    /// <summary>Removes one active game from the authenticated account's wishlist.</summary>
    /// <param name="gameId">The game to remove.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task RemoveWishlistGameAsync(long gameId, CancellationToken ct = default);

    /// <summary>Creates a directed follow and notifies the followed account.</summary>
    /// <param name="request">The account to follow.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task FollowAsync(FollowUserRequest request, CancellationToken ct = default);

    /// <summary>Removes an existing follow made by the authenticated account.</summary>
    /// <param name="userId">The followed account ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    Task UnfollowAsync(long userId, CancellationToken ct = default);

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
    /// Deletes another eligible account as a current Admin and retains its ID.
    /// Removes the target's account data, roles, and credentials.
    /// Rejects Admin targets and repeat deletion.
    /// </summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes when account deletion is committed.</returns>
    Task DeleteAsync(long id, CancellationToken ct = default);

    /// <summary>
    /// Deletes the authenticated User or Moderator, except accounts with Admin membership.
    /// </summary>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes when account deletion is committed.</returns>
    Task DeleteSelfAsync(CancellationToken ct = default);
}
