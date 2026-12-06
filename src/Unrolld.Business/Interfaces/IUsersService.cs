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
    /// Removes another non-Admin account, credentials, and identity links.
    /// Retains associated resource content with anonymous attribution.
    /// Requires a current Admin and rejects administrative self-deletion.
    /// </summary>
    /// <param name="id">The target account ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes when account deletion is committed.</returns>
    Task DeleteAsync(string id, CancellationToken ct = default);

    /// <summary>
    /// Removes the authenticated account and credentials without a client-selected target.
    /// Requires a recognized role and preserves another working Admin for Admin self-deletion.
    /// </summary>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes after deletion commits.</returns>
    Task DeleteSelfAsync(CancellationToken ct = default);
}
