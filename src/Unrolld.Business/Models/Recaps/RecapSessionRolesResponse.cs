namespace Unrolld.Business.Models.Recaps;

public sealed class RecapSessionRolesResponse
{
    public long MasterSessionCount { get; init; }
    public long PlayerSessionCount { get; init; }
    public IReadOnlyList<RecapRankResponse> TopMasters { get; init; } = [];
}
