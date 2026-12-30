using System.Text.Json.Serialization;
using Unrolld.Business.Models.Users;

namespace Unrolld.Business.Models.Review;

public sealed class ReviewListItemResponse : ReviewResponse
{
    public long GameId { get; init; }
    public string GameName { get; init; } = string.Empty;
    public long? GameLogoId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UserResponse? Author { get; init; }
}
