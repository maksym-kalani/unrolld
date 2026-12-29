using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Campaign;

public sealed class TransferCampaignMasterRequest
{
    [Required]
    [Range(1, long.MaxValue)]
    public long UserId { get; init; }
}
