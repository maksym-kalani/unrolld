using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Interfaces;

/// <summary>Creates campaigns and reads current campaigns and their history.</summary>
public interface ICampaignService
{
    /// <summary>Creates a campaign with the caller as its only participant and master.</summary>
    /// <param name="request">The name, game ID, and mode.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The new campaign's current state and active user IDs.</returns>
    Task<CampaignResponse> CreateAsync(CreateCampaignRequest request, CancellationToken ct = default);

    /// <summary>Lists current campaigns that match the filters.</summary>
    /// <param name="request">The filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected page and pagination data.</returns>
    Task<PagedResponse<CampaignResponse>> QueryAsync(CampaignQueryRequest request, CancellationToken ct = default);

    /// <summary>Reads a page of combined campaign history, newest effective date first.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="request">The selected page and page size.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The history page, or null if the campaign does not exist.</returns>
    Task<PagedResponse<CampaignHistoryItem>?> GetHistoryAsync(Guid id, CampaignHistoryQueryRequest request,
        CancellationToken ct = default);
}
