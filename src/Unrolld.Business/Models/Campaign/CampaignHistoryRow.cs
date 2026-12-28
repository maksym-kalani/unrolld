namespace Unrolld.Business.Models.Campaign;

internal sealed class CampaignHistoryRow
{
    public CampaignHistorySource Source { get; init; }
    public Guid SourceId { get; init; }
    public bool IsEnd { get; init; }
    public DateOnly EffectiveOn { get; init; }
    public DateTime RecordedAt { get; init; }
    public required string ActorUserId { get; init; }
    public CampaignHistoryFact Fact { get; init; }
    public string? Cause { get; init; }
    public string? UserId { get; init; }
    public string? PreviousMasterUserId { get; init; }
    public string? PreviousStatus { get; init; }
    public string? LifecycleKind { get; init; }
    public bool? PreviousIsOneshot { get; init; }
    public bool? NewIsOneshot { get; init; }
}
