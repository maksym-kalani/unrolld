using System.Text.Json.Serialization;

namespace Unrolld.Business.Models.Game;

[JsonDerivedType(typeof(GameRecoveryResponse))]
public class GameResponse
{
    public long Id { get; set; }
    public string Name { get; set; } = default!;
    public string? Description { get; set; }
    public IReadOnlyList<GameLinkResponse> Links { get; set; } = [];
    public IReadOnlyList<string> Tags { get; set; } = [];
    public long? LogoId { get; set; }
    public long? ArtworkId { get; set; }
    public DateTime CreatedAt { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GameRatingSummary? RatingSummary { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? FavoriteCount { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? WishlistCount { get; set; }
}
