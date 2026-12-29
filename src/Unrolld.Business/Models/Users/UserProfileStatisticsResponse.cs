namespace Unrolld.Business.Models.Users;

public sealed class UserProfileStatisticsResponse
{
    public long MasterSessionCount { get; init; }
    public long PlayerSessionCount { get; init; }
    public long GameCount { get; init; }
    public long CampaignCount { get; init; }
}
