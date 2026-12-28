using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignQueryRequest : PagedRequest
{
    [NoNullByte]
    public string? Name { get; set; }

    [NoNullByte]
    public string? MemberUserId { get; set; }

    [EnumDataType(typeof(CampaignStatus))]
    public CampaignStatus? Status { get; set; }

    public Guid? GameId { get; set; }
}
