using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Campaign;

public sealed class CreateCampaignRequest
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Name { get; set; } = default!;

    [Required]
    [Range(1, long.MaxValue)]
    public long? GameId { get; set; }

    [Required]
    public bool? IsOneshot { get; set; }

    public DateOnly? OneshotSessionDate { get; set; }
    public UpdateCampaignScheduleRequest? Schedule { get; set; }
}
