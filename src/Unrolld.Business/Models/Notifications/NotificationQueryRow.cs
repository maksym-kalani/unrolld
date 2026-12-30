using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Models.Notifications;

internal sealed class NotificationQueryRow
{
    public UserResponse? Actor { get; init; }
    public UserResponse? Participant { get; init; }
    public UserResponse? NewMaster { get; init; }
    public string? CampaignName { get; init; }
    public long? GameLogoId { get; init; }
    public required Notification Notification { get; init; }
    public CampaignInvitationResponse? PendingInvitation { get; init; }
}
