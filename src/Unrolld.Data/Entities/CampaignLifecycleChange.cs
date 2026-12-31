namespace Unrolld.Data.Entities;

public sealed class CampaignLifecycleChange
{
    public long Id { get; init; }
    public long CampaignId { get; init; }
    public Campaign Campaign { get; init; } = default!;
    public CampaignLifecycleChangeKind Kind { get; init; }
    public required long ActorUserId { get; init; }
    public DateOnly EffectiveOn { get; init; }
    public DateTime RecordedAt { get; init; }
    public bool? PreviousIsOneshot { get; init; }
    public bool? NewIsOneshot { get; init; }
}
