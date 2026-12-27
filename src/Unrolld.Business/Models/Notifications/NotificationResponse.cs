namespace Unrolld.Business.Models.Notifications;

public class NotificationResponse
{
    public Guid Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string Kind { get; init; }
    public required NotificationContext Context { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool IsRead { get; init; }
}
