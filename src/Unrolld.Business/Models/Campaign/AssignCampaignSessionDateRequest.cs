using System.ComponentModel.DataAnnotations;

namespace Unrolld.Business.Models.Campaign;

public sealed class AssignCampaignSessionDateRequest
{
    [Required]
    public DateOnly? Date { get; init; }
}
