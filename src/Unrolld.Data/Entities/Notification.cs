namespace Unrolld.Data.Entities;

public class Notification
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 5000;
    public const int KindMaxLength = 26;

    public long Id { get; init; }
    public required long RecipientId { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required NotificationKind Kind { get; init; }
    public long? ActorUserId { get; init; }
    public long? ParticipantUserId { get; init; }
    public long? PreviousMasterUserId { get; init; }
    public long? NewMasterUserId { get; init; }
    public long? CampaignId { get; init; }
    public long? InvitationId { get; init; }
    public long? SessionId { get; init; }
    public long? RecapId { get; init; }
    public int? Year { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? SeenAt { get; set; }
}
