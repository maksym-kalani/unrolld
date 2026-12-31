using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Review;

namespace Unrolld.Business.Interfaces;

/// <summary>Reads and changes reviews.</summary>
public interface IReviewService
{
    /// <summary>Returns reviews with their game and visible author details.</summary>
    /// <param name="request">The filters, page, and sort controls.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The requested review page.</returns>
    Task<PagedResponse<ReviewListItemResponse>> QueryAsync(ReviewQueryRequest request,
        CancellationToken ct = default);

    /// <summary>Creates a review for the authenticated author.</summary>
    /// <param name="request">The game ID and review fields.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The saved review.</returns>
    Task<ReviewResponse> CreateAsync(CreateReviewRequest request, CancellationToken ct = default);

    /// <summary>Replaces the fields of the authenticated author's review.</summary>
    /// <param name="reviewId">The review ID.</param>
    /// <param name="request">The replacement fields.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The saved review.</returns>
    Task<ReviewResponse> UpdateAsync(long reviewId, UpdateReviewRequest request,
        CancellationToken ct = default);

    /// <summary>Removes a review as its author or an authorized moderator.</summary>
    /// <param name="reviewId">The review ID.</param>
    /// <param name="ct">The cancellation token.</param>
    Task DeleteAsync(long reviewId, CancellationToken ct = default);
}
