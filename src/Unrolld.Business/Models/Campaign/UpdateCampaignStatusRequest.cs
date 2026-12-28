using System.ComponentModel.DataAnnotations;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Models.Campaign;

public sealed class UpdateCampaignStatusRequest
{
    [Required, AllowedValues(nameof(CampaignStatus.Ongoing), nameof(CampaignStatus.Paused), nameof(CampaignStatus.Ended))]
    public string Status { get; init; } = default!;
}
