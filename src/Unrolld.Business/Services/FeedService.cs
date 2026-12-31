using Microsoft.EntityFrameworkCore;
using NodaTime;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Feed;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public sealed class FeedService(AppDbContext context, IAuthContext authContext, TimeProvider timeProvider,
    DateTimeZone instanceZone) : IFeedService
{
    /// <inheritdoc />
    public Task<PagedResponse<FeedItemResponse>> QueryAsync(FeedQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var viewerId = authContext.GetUserIdOrThrow();
        var now = timeProvider.GetUtcNow();
        var zoneId = instanceZone.Id;
        var today = InstanceCalendarHelper.GetDate(now, instanceZone);
        var followedUsers = context.VisibleDirectoryUsers(now.UtcDateTime).AsNoTracking()
            .Where(user => context.UserFollows.Any(follow => follow.FollowerId == viewerId && follow.FollowedId == user.Id));
        var followedIds = followedUsers.Select(user => user.Id);
        var events = Reviews(followedIds).Concat(Joins(followedIds)).Concat(Completions(followedIds))
            .Concat(FirstPlays(followedIds, today));
        var items = from row in events
                    join user in context.Users.AsNoTracking() on row.UserId equals user.Id
                    select new { Row = row, user.UserName, user.ProfilePictureId };
        var page = new PagedRequest { Page = request.Page, PageSize = request.PageSize };
        return items.ToPagedResponseAsync(page,
            query => query.OrderByDescending(item => item.Row.PlayedOn ?? DateOnly.FromDateTime(
                    TimeZoneInfo.ConvertTimeBySystemTimeZoneId(item.Row.RecordedAt!.Value, zoneId)))
                .ThenBy(item => item.Row.RecordedAt == null).ThenByDescending(item => item.Row.RecordedAt)
                .ThenBy(item => item.Row.Kind).ThenBy(item => item.Row.SourceId).ThenBy(item => item.Row.UserId),
            item => item, item => item.Row.ToResponse(item.UserName!, item.ProfilePictureId, instanceZone), ct);
    }

    private IQueryable<FeedEventRow> Reviews(IQueryable<long> followedIds) =>
        from review in context.Reviews.AsNoTracking()
        where followedIds.Contains(review.AuthorId)
        select new FeedEventRow
        {
            Kind = FeedEventKind.ReviewPosted,
            SourceId = review.Id,
            UserId = review.AuthorId,
            ResourceId = review.GameId,
            ResourceName = review.Game.Name,
            GameLogoId = review.Game.LogoId,
            RecordedAt = review.CreatedAt,
            PlayedOn = null,
        };

    private IQueryable<FeedEventRow> Joins(IQueryable<long> followedIds) =>
        from participant in context.CampaignParticipants.AsNoTracking()
        where followedIds.Contains(participant.UserId)
        from period in participant.Periods
        where period.StartCause == CampaignHistoryCause.InvitationAccepted
        join campaign in context.Campaigns on participant.CampaignId equals campaign.Id
        select new FeedEventRow
        {
            Kind = FeedEventKind.CampaignJoined,
            SourceId = period.Id,
            UserId = participant.UserId,
            ResourceId = campaign.Id,
            ResourceName = campaign.Name,
            GameLogoId = context.Games.Where(game => game.Id == campaign.GameId).Select(game => game.LogoId).FirstOrDefault(),
            RecordedAt = period.StartedAt,
            PlayedOn = null,
        };

    private IQueryable<FeedEventRow> Completions(IQueryable<long> followedIds) =>
        from participant in context.CampaignParticipants.AsNoTracking()
        where followedIds.Contains(participant.UserId)
        join completion in context.CampaignCompletions on participant.CampaignId equals completion.CampaignId
        where completion.Cause == CampaignHistoryCause.ManualCompletion
            && participant.Periods.Any(period => period.StartedAt <= completion.RecordedAt
                && (period.EndedAt == null || period.EndedAt > completion.RecordedAt))
        join campaign in context.Campaigns on completion.CampaignId equals campaign.Id
        select new FeedEventRow
        {
            Kind = FeedEventKind.CampaignCompleted,
            SourceId = completion.Id,
            UserId = participant.UserId,
            ResourceId = campaign.Id,
            ResourceName = campaign.Name,
            GameLogoId = context.Games.Where(game => game.Id == campaign.GameId).Select(game => game.LogoId).FirstOrDefault(),
            RecordedAt = completion.RecordedAt,
            PlayedOn = null,
        };

    private IQueryable<FeedEventRow> FirstPlays(IQueryable<long> followedIds, DateOnly today) =>
        from participant in context.CampaignParticipants.AsNoTracking()
        where followedIds.Contains(participant.UserId)
        join session in context.CampaignSessions.Select(context.SessionProjection(today))
            on participant.CampaignId equals session.Session.CampaignId
        where session.Status == CampaignSessionStatus.Held && session.CoveredUserIds.Contains(participant.UserId)
        join game in context.Games on session.Session.Campaign.GameId equals game.Id
        group session.Session.Date by new { participant.UserId, game.Id, game.Name, game.LogoId } into sessions
        select new FeedEventRow
        {
            Kind = FeedEventKind.GameFirstPlayed,
            SourceId = sessions.Key.Id,
            UserId = sessions.Key.UserId,
            ResourceId = sessions.Key.Id,
            ResourceName = sessions.Key.Name,
            GameLogoId = sessions.Key.LogoId,
            RecordedAt = null,
            PlayedOn = sessions.Min(),
        };
}
