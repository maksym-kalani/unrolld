using Unrolld.Business.Models.Feed;

namespace Unrolld.Business.Mappers;

internal static class FeedMapper
{
    public static FeedItemResponse ToResponse(this FeedEventRow row, string userName, long? profilePictureId) => new()
    {
        Kind = row.Kind.ToString(),
        UserId = row.UserId,
        UserName = userName,
        ProfilePictureId = profilePictureId,
        RecordedAt = row.RecordedAt,
        PlayedOn = row.PlayedOn,
        Context = row.Kind switch
        {
            FeedEventKind.ReviewPosted => new FeedItemContext
            {
                ReviewId = row.SourceId,
                GameId = row.ResourceId,
                GameName = row.ResourceName,
            },
            FeedEventKind.GameFirstPlayed => new FeedItemContext
            {
                GameId = row.ResourceId,
                GameName = row.ResourceName,
            },
            _ => new FeedItemContext { CampaignId = row.ResourceId, CampaignName = row.ResourceName },
        },
    };
}
