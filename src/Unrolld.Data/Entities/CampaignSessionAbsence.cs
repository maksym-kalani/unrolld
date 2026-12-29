namespace Unrolld.Data.Entities;

public sealed class CampaignSessionAbsence
{
    public long SessionId { get; init; }
    public long ParticipantId { get; init; }
    public CampaignParticipant Participant { get; init; } = default!;
}
