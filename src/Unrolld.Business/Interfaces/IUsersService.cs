using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Lists accounts and removes account access and identity data.
/// </summary>
public interface IUsersService
{
    /// <summary>
    /// Lists non-deleted accounts with public fields and username search for recognized roles.
    /// </summary>
    /// <param name="request">The username search, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected account page and pagination data.</returns>
    Task<PagedResponse<UserResponse>> QueryAsync(UserQueryRequest request, CancellationToken ct = default);

    /// <summary>
    /// Lists accounts with staff fields, search, and filters for Moderator and Admin callers.
    /// Excludes deleted accounts unless the deleted-only filter is selected.
    /// </summary>
    /// <param name="request">The staff filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected staff account page and pagination data.</returns>
    Task<PagedResponse<StaffUserResponse>> QueryStaffAsync(
        StaffUserQueryRequest request, CancellationToken ct = default);

    /// <summary>
    /// Marks another account as deleted and replaces its identity details.
    /// Removes roles and password, locks the account, and revokes active refresh tokens.
    /// Rejects self-deletion and repeat deletion.
    /// </summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes when account deletion is committed.</returns>
    Task DeleteAsync(string id, CancellationToken ct = default);
}
