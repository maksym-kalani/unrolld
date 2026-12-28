namespace Unrolld.Data.Entities;

public sealed class CampaignCharacter
{
    public Guid Id { get; init; }
    public Guid CampaignParticipantId { get; init; }
    public CampaignParticipant Participant { get; init; } = default!;
    public string Name { get; set; } = default!;
    public Guid? PictureId { get; set; }
    public ICollection<CampaignCharacterActivityPeriod> ActivityPeriods { get; } = [];
}
