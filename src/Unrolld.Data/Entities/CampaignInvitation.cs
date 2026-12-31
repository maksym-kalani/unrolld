namespace Unrolld.Data.Entities;

public sealed class CampaignInvitation
{
    public long Id { get; init; }
    public long CampaignId { get; init; }
    public Campaign Campaign { get; init; } = default!;
    public required long SenderUserId { get; init; }
    public required long RecipientUserId { get; init; }
    public DateTime CreatedAt { get; init; }
    public CampaignInvitationDecision? Decision { get; set; }
    public uint Version { get; set; }
}
