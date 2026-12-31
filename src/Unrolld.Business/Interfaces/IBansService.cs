using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Creates, lifts, and lists account bans.
/// </summary>
public interface IBansService
{
    /// <summary>
    /// Bans a lower-ranked live account and revokes its active refresh tokens.
    /// Replaces one active ban; rejects multiple active bans, self-bans, and non-future expiry.
    /// Preserves independent Identity lockout state.
    /// </summary>
    /// <param name="request">The target account, reason, and optional expiry time.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>A task that completes when the ban is committed.</returns>
    Task BanUserAsync(BanUserRequest request, CancellationToken ct = default);

    /// <summary>
    /// Lifts one active ban on a lower-ranked live account and resets its failed-access count.
    /// Rejects multiple active bans and preserves independent Identity lockout state.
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
