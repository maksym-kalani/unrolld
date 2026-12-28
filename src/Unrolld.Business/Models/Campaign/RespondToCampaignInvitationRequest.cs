using System.ComponentModel.DataAnnotations;

namespace Unrolld.Business.Models.Campaign;

public sealed class RespondToCampaignInvitationRequest
{
    public const string Accept = "accept";
    public const string Decline = "decline";

    [Required, AllowedValues(Accept, Decline)]
    public string Decision { get; init; } = default!;
}
