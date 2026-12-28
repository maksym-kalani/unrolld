namespace Unrolld.Data.Entities;

public sealed class CampaignLifecycleChange
{
    public Guid Id { get; init; }
    public Guid CampaignId { get; init; }
    public CampaignLifecycleChangeKind Kind { get; init; }
    public required string ActorUserId { get; init; }
    public DateOnly EffectiveOn { get; init; }
    public DateTime RecordedAt { get; init; }
    public bool? PreviousIsOneshot { get; init; }
    public bool? NewIsOneshot { get; init; }
}
