using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Feed;

namespace Unrolld.Business.Interfaces;

/// <summary>Reads the authenticated viewer's activity feed.</summary>
public interface IFeedService
{
    /// <summary>Gets one page of visible activity from followed accounts.</summary>
    /// <param name="request">The page selection.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The newest matching activity and page metadata.</returns>
    Task<PagedResponse<FeedItemResponse>> QueryAsync(FeedQueryRequest request, CancellationToken ct = default);
}
