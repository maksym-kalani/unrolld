using Unrolld.Business.Models.Campaign;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Models.Notifications;

internal sealed class NotificationQueryRow
{
    public required Notification Notification { get; init; }
    public CampaignInvitationResponse? PendingInvitation { get; init; }
}
