using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Lists accounts and removes account access and identity data.
/// </summary>
public interface IUsersService
{
    /// <summary>
    /// Lists visible accounts using username search and public paging controls.
    /// Returns account ID, username, creation time, and role names only.
    /// </summary>
    /// <param name="request">The account ID, search, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected account page and pagination data.</returns>
    Task<PagedResponse<UserResponse>> QueryAsync(UserQueryRequest request, CancellationToken ct = default);

    /// <summary>
    /// Lists account details for staff using staff filters and paging controls.
    /// </summary>
    /// <param name="request">The staff filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected account page and pagination data.</returns>
    Task<PagedResponse<StaffUserResponse>> QueryStaffAsync(StaffUserQueryRequest request, CancellationToken ct = default);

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
