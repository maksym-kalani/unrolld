using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Unrolld.Business.Constants;

namespace Unrolld.Business.Models.Notifications;

public sealed class NotificationContext
{
    [Required]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [Range(1, long.MaxValue, ErrorMessage = StringConstants.InvalidIdentifier)]
    public long? ActorUserId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [Range(1, long.MaxValue, ErrorMessage = StringConstants.InvalidIdentifier)]
    public long? ParticipantUserId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [Range(1, long.MaxValue, ErrorMessage = StringConstants.InvalidIdentifier)]
    public long? PreviousMasterUserId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [Range(1, long.MaxValue, ErrorMessage = StringConstants.InvalidIdentifier)]
    public long? NewMasterUserId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [Range(1, long.MaxValue, ErrorMessage = StringConstants.InvalidIdentifier)]
    public long? CampaignId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [Range(1, long.MaxValue, ErrorMessage = StringConstants.InvalidIdentifier)]
    public long? InvitationId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [Range(1, long.MaxValue, ErrorMessage = StringConstants.InvalidIdentifier)]
    public long? SessionId { get; init; }
}
