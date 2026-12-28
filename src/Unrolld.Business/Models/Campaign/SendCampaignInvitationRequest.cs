using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Campaign;

public sealed class SendCampaignInvitationRequest
{
    [Required, NoNullByte]
    public string UserId { get; init; } = default!;
}
