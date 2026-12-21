using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystemReview;

namespace Unrolld.Business.Interfaces;

/// <summary>Reads and changes reviews for game systems.</summary>
public interface IGameSystemReviewService
{
    /// <summary>Returns a sorted page of reviews for an active game system.</summary>
    /// <param name="gameSystemId">The game system ID.</param>
    /// <param name="request">The page and sort controls.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The requested review page.</returns>
    Task<PagedResponse<GameSystemReviewResponse>> QueryAsync(Guid gameSystemId,
        GameSystemReviewQueryRequest request, CancellationToken ct = default);

    /// <summary>Creates a review for the authenticated author.</summary>
    /// <param name="gameSystemId">The game system ID.</param>
    /// <param name="request">The review fields.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The saved review.</returns>
    Task<GameSystemReviewResponse> CreateAsync(Guid gameSystemId,
        CreateGameSystemReviewRequest request, CancellationToken ct = default);

    /// <summary>Replaces the fields of the authenticated author's review.</summary>
    /// <param name="gameSystemId">The game system ID.</param>
    /// <param name="reviewId">The review ID.</param>
    /// <param name="request">The replacement fields.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The saved review.</returns>
    Task<GameSystemReviewResponse> UpdateAsync(Guid gameSystemId, Guid reviewId,
        UpdateGameSystemReviewRequest request, CancellationToken ct = default);

    /// <summary>Removes a review as its author or an authorized moderator.</summary>
    /// <param name="gameSystemId">The game system ID.</param>
    /// <param name="reviewId">The review ID.</param>
    /// <param name="ct">The cancellation token.</param>
    Task DeleteAsync(Guid gameSystemId, Guid reviewId, CancellationToken ct = default);
}
