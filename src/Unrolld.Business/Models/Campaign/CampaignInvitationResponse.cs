using System.Text.Json.Serialization;

namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignInvitationResponse
{
    public long Id { get; init; }
    public long CampaignId { get; init; }
    public required string CampaignName { get; init; }
    public required string CampaignStatus { get; init; }
    public required long SenderUserId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SenderUsername { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? SenderProfilePictureId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? GameLogoId { get; init; }

    public DateTime CreatedAt { get; init; }
    public DateTimeOffset CreatedAtLocal { get; internal set; }
}
