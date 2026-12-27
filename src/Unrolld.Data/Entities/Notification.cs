namespace Unrolld.Data.Entities;

public class Notification
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 5000;
    public const int KindMaxLength = 26;

    public Guid Id { get; init; }
    public required string RecipientId { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required NotificationKind Kind { get; init; }
    public string? ActorUserId { get; init; }
    public string? ParticipantUserId { get; init; }
    public string? PreviousMasterUserId { get; init; }
    public string? NewMasterUserId { get; init; }
    public Guid? CampaignId { get; init; }
    public Guid? InvitationId { get; init; }
    public Guid? SessionId { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? SeenAt { get; set; }
}
