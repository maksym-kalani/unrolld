namespace Unrolld.Data.Entities;

public sealed class CampaignInvitation
{
    public Guid Id { get; init; }
    public Guid CampaignId { get; init; }
    public Campaign Campaign { get; init; } = default!;
    public required string SenderUserId { get; init; }
    public required string RecipientUserId { get; init; }
    public DateTime CreatedAt { get; init; }
    public CampaignInvitationDecision? Decision { get; set; }
    public uint Version { get; set; }
}
