namespace Unrolld.Business.Models.Recaps;

public sealed class RecapSharedPlayResponse
{
    public long CoPlayerCount { get; init; }
    public IReadOnlyList<RecapRankResponse> TopCoPlayers { get; init; } = [];
}
