namespace Unrolld.Data.Entities;

public sealed class CampaignCompletion
{
    public Guid Id { get; init; }
    public Guid CampaignId { get; init; }
    public string ActorUserId { get; init; } = default!;
    public DateOnly CompletedOn { get; init; }
    public DateTime RecordedAt { get; init; }
}
