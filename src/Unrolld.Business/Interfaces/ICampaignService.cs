using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Interfaces;

/// <summary>Creates campaigns and reads the campaign directory and detail.</summary>
public interface ICampaignService
{
    /// <summary>Creates a campaign with the caller as its only participant and master.</summary>
    /// <param name="request">The name, game ID, and mode.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The new campaign summary.</returns>
    Task<CampaignResponse> CreateAsync(CreateCampaignRequest request, CancellationToken ct = default);

    /// <summary>Lists campaign summaries that match the filters.</summary>
    /// <param name="request">The filters, sort order, and page selection.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The selected page and pagination data.</returns>
    Task<PagedResponse<CampaignResponse>> QueryAsync(CampaignQueryRequest request, CancellationToken ct = default);

    /// <summary>Reads a campaign and its complete histories from one snapshot.</summary>
    /// <param name="id">The campaign ID.</param>
    /// <param name="ct">The cancellation token for database operations.</param>
    /// <returns>The campaign detail, or null if the campaign does not exist.</returns>
    Task<CampaignDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);
}
