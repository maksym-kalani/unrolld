namespace Unrolld.Data.Entities;

public sealed class CampaignParticipant
{
    public Guid Id { get; init; }
    public Guid CampaignId { get; init; }
    public string UserId { get; init; } = default!;
    public ICollection<CampaignParticipationPeriod> Periods { get; } = [];
}
