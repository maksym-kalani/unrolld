using NodaTime;
using Unrolld.Business.Models.Feed;

namespace Unrolld.Business.Mappers;

internal static class FeedMapper
{
    public static FeedItemResponse ToResponse(this FeedEventRow row, string userName, long? profilePictureId, DateTimeZone zone) => new()
    {
        Kind = row.Kind.ToString(),
        UserId = row.UserId,
        UserName = userName,
        ProfilePictureId = profilePictureId,
        RecordedAt = row.RecordedAt,
        RecordedAtLocal = row.RecordedAt is { } recordedAt
            ? Instant.FromDateTimeUtc(recordedAt).InZone(zone).ToDateTimeOffset()
            : null,
        PlayedOn = row.PlayedOn,
        Context = row.Kind switch
        {
            FeedEventKind.ReviewPosted => new FeedItemContext
            {
                ReviewId = row.SourceId,
                GameId = row.ResourceId,
                GameName = row.ResourceName,
                GameLogoId = row.GameLogoId,
            },
            FeedEventKind.GameFirstPlayed => new FeedItemContext
            {
                GameId = row.ResourceId,
                GameName = row.ResourceName,
                GameLogoId = row.GameLogoId,
            },
            _ => new FeedItemContext { CampaignId = row.ResourceId, CampaignName = row.ResourceName, GameLogoId = row.GameLogoId },
        },
    };
}
