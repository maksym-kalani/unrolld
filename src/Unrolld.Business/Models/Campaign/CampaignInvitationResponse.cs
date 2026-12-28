using System.Text.Json.Serialization;

namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignInvitationResponse
{
    public Guid Id { get; init; }
    public Guid CampaignId { get; init; }
    public required string CampaignName { get; init; }
    public required string CampaignStatus { get; init; }
    public required string SenderUserId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SenderUsername { get; init; }

    public DateTime CreatedAt { get; init; }
}
