using System.Text.Json.Serialization;

namespace Unrolld.Business.Models.Game;

[JsonDerivedType(typeof(GameRecoveryResponse))]
public class GameResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = default!;
    public string? Description { get; set; }
    public IReadOnlyList<GameLinkResponse> Links { get; set; } = [];
    public IReadOnlyList<string> Tags { get; set; } = [];
    public Guid? LogoId { get; set; }
    public Guid? ArtworkId { get; set; }
    public DateTime CreatedAt { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GameRatingSummary? RatingSummary { get; set; }
}
