namespace Unrolld.Data.Entities;

public sealed class CampaignCharacter
{
    public long Id { get; init; }
    public long CampaignParticipantId { get; init; }
    public CampaignParticipant Participant { get; init; } = default!;
    public string Name { get; set; } = default!;
    public long? PictureId { get; set; }
    public ICollection<CampaignCharacterActivityPeriod> ActivityPeriods { get; } = [];
}
