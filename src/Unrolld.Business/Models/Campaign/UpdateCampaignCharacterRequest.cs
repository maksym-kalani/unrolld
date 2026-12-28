using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Campaign;

public sealed class UpdateCampaignCharacterRequest
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Name { get; set; } = default!;

    [Required]
    public bool? IsActive { get; set; }
}
