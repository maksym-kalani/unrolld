namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignCompletionResponse
{
    public Guid Id { get; init; }
    public DateOnly CompletedOn { get; init; }
    public DateTime RecordedAt { get; init; }
    public required string ActorUserId { get; init; }
}
