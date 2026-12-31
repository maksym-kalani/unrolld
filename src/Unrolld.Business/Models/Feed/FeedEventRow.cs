namespace Unrolld.Business.Models.Feed;

internal sealed class FeedEventRow
{
    public FeedEventKind Kind { get; init; }
    public long SourceId { get; init; }
    public long UserId { get; init; }
    public long ResourceId { get; init; }
    public required string ResourceName { get; init; }
    public long? GameLogoId { get; init; }
    public DateTime? RecordedAt { get; init; }
    public DateOnly? PlayedOn { get; init; }
}
