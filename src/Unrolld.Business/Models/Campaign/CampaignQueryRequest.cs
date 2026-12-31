using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignQueryRequest : PagedRequest
{
    [Range(1, long.MaxValue)]
    public long? Id { get; set; }

    [NoNullByte]
    public string? Name { get; set; }

    [Range(1, long.MaxValue)]
    public long? MemberUserId { get; set; }

    [EnumDataType(typeof(CampaignStatus))]
    public CampaignStatus? Status { get; set; }

    [Range(1, long.MaxValue)]
    public long? GameId { get; set; }
}
