using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Creates, lifts, and lists account bans.
/// </summary>
public interface IBansService
{
    /// <summary>
    /// Bans a lower-ranked account and revokes its active refresh tokens.
    /// Replaces any active ban and rejects self-bans or an expiry that is not in the future.
    /// </summary>
    /// <param name="request">The target account, reason, and optional expiry time.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes when the ban is committed.</returns>
    Task BanUserAsync(BanUserRequest request, CancellationToken ct = default);

    /// <summary>
    /// Lifts the active ban and resets the failed-access count on a lower-ranked account.
    /// Preserves independent failed-password lockout.
    /// </summary>
    /// <param name="request">The target account and reason for lifting the ban.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes when the ban is lifted.</returns>
    Task UnbanUserAsync(UnbanUserRequest request, CancellationToken ct = default);

    /// <summary>
    /// Lists bans with the requested filters, sort order, and pagination.
    /// </summary>
    /// <param name="request">The ban filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected ban page and pagination data.</returns>
    Task<PagedResponse<UserBanResponse>> QueryAsync(BanQueryRequest request, CancellationToken ct = default);
}
