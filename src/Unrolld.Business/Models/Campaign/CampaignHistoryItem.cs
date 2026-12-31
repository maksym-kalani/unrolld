namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignHistoryItem
{
    public required string Kind { get; init; }
    public required long ActorUserId { get; init; }
    public DateOnly EffectiveOn { get; init; }
    public DateTime RecordedAt { get; init; }
    public required CampaignHistoryContext Context { get; init; }
}
