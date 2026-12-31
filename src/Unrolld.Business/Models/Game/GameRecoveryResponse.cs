using System.Text.Json.Serialization;

namespace Unrolld.Business.Models.Game;

public sealed class GameRecoveryResponse : GameResponse
{
    [JsonPropertyName("deleted_at")]
    public DateTime? DeletedAt { get; init; }
}
