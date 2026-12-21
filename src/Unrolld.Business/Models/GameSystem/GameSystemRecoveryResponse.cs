using System.Text.Json.Serialization;

namespace Unrolld.Business.Models.GameSystem;

public sealed class GameSystemRecoveryResponse : GameSystemResponse
{
    [JsonPropertyName("deleted_at")]
    public DateTime? DeletedAt { get; init; }
}
