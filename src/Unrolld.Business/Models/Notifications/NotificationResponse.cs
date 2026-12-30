using System.Text.Json.Serialization;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Users;

namespace Unrolld.Business.Models.Notifications;

public class NotificationResponse
{
    public long Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string Kind { get; init; }
    public required NotificationContext Context { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTimeOffset CreatedAtLocal { get; init; }
    public bool IsSeen { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UserResponse? Actor { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UserResponse? Participant { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UserResponse? NewMaster { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CampaignName { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? GameLogoId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CampaignInvitationResponse? PendingInvitation { get; init; }
}
