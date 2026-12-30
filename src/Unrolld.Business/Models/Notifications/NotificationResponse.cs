using System.Text.Json.Serialization;
using Unrolld.Business.Models.Campaign;

namespace Unrolld.Business.Models.Notifications;

public class NotificationResponse
{
    public long Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string Kind { get; init; }
    public required NotificationContext Context { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool IsSeen { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CampaignInvitationResponse? PendingInvitation { get; init; }
}
