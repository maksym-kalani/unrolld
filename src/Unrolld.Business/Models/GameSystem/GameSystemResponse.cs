using System.Text.Json.Serialization;

namespace Unrolld.Business.Models.GameSystem;

[JsonDerivedType(typeof(GameSystemRecoveryResponse))]
public class GameSystemResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = default!;
    public string? Description { get; set; }
    public IReadOnlyList<GameSystemLinkResponse> Links { get; set; } = [];
    public IReadOnlyList<string> Tags { get; set; } = [];
    public Guid? LogoId { get; set; }
    public Guid? ArtworkId { get; set; }
    public DateTime CreatedAt { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GameSystemRatingSummary? RatingSummary { get; set; }
}
