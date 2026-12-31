using System.Text.Json.Serialization;

namespace Unrolld.Business.Models.Feed;

public sealed class FeedItemResponse
{
    public required string Kind { get; init; }
    public long UserId { get; init; }
    public required string UserName { get; init; }
    public long? ProfilePictureId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? RecordedAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? RecordedAtLocal { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? PlayedOn { get; init; }

    public required FeedItemContext Context { get; init; }
}
