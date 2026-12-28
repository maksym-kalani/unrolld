namespace Unrolld.Data.Entities;

public sealed class CampaignCharacterActivityPeriod
{
    public Guid Id { get; init; }
    public Guid CharacterId { get; init; }
    public CampaignCharacter Character { get; init; } = default!;
    public DateOnly StartedOn { get; init; }
    public DateTime StartedAt { get; init; }
    public DateOnly? EndedOn { get; set; }
    public DateTime? EndedAt { get; set; }
}
