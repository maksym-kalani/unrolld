namespace Unrolld.Business.Models.Recaps;

public sealed class RecapPlayActivityResponse
{
    public long SessionCount { get; init; }
    public long GameCount { get; init; }
    public long CampaignCount { get; init; }
    public IReadOnlyList<RecapRankResponse> TopGames { get; init; } = [];
    public IReadOnlyList<RecapRankResponse> TopCampaigns { get; init; } = [];
    public IReadOnlyList<RecapRankResponse> TopTags { get; init; } = [];
}
