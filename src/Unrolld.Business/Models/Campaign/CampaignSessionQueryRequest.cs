using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignSessionQueryRequest
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, PagedRequest.MaxPageSize)]
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;

    [EnumDataType(typeof(CampaignSessionPeriod))]
    public CampaignSessionPeriod? Period { get; init; }

    [EnumDataType(typeof(CampaignSessionStatus))]
    public CampaignSessionStatus? Status { get; init; }
}
