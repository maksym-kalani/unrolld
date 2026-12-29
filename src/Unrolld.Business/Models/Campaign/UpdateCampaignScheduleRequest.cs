using System.ComponentModel.DataAnnotations;

namespace Unrolld.Business.Models.Campaign;

public sealed class UpdateCampaignScheduleRequest
{
    [Required]
    [MinLength(1)]
    [MaxLength(7)]
    public string[] Weekdays { get; set; } = default!;

    public DateOnly? TrackingStartDate { get; set; }
}
