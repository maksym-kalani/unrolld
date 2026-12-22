using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Lists accounts and removes account access and identity data.
/// </summary>
public interface IUsersService
{
    /// <summary>
    /// Lists accounts with the requested search, role, ban, deletion, and pagination filters.
    /// Excludes deleted accounts when no deletion filter is supplied.
    /// </summary>
    /// <param name="request">The account filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected account page and pagination data.</returns>
    Task<PagedResponse<UserResponse>> QueryAsync(UserQueryRequest request, CancellationToken ct = default);

    /// <summary>
    /// Removes another non-Admin account's personal data and credentials.
    /// Retains the account ID, resource references, and a stored replacement username.
    /// Requires a current Admin and rejects administrative self-deletion.
    /// </summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes when account deletion is committed.</returns>
    Task DeleteAsync(string id, CancellationToken ct = default);

    /// <summary>
    /// Removes personal data and credentials from the authenticated account, retaining its ID.
    /// Requires User or Moderator membership and rejects every Admin membership.
    /// </summary>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes after deletion commits.</returns>
    Task DeleteSelfAsync(CancellationToken ct = default);
}
