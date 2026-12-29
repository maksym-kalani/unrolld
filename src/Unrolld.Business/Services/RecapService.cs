using Microsoft.EntityFrameworkCore;
using NodaTime;
using Unrolld.Business.Constants;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Models.Recaps;
using Unrolld.Data;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public sealed class RecapService(AppDbContext context, IAuthContext authContext, INotificationsService notifications,
    TimeProvider timeProvider, DateTimeZone instanceZone) : IRecapService
{
    private const int EarliestIssueYear = 2027;
    private const int BatchSize = 10;
    private static readonly SortMap<UserRecap> SortMap = new SortMap<UserRecap>(nameof(UserRecap.Year), SortDirection.Desc,
        recap => recap.Id).Add(nameof(UserRecap.Year), recap => recap.Year);

    /// <inheritdoc />
    public Task<PagedResponse<UserRecapResponse>> QueryAsync(RecapQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var ownerId = authContext.GetUserIdOrThrow();
        var query = context.UserRecaps.AsNoTracking().Where(recap => recap.UserId == ownerId);
        if (request.Year is { } year)
            query = query.Where(recap => recap.Year == year);

        var page = new PagedRequest { Page = request.Page, PageSize = request.PageSize };
        return query.ToPagedResponseAsync(page, SortMap, recap => recap.ToResponse(), ct);
    }

    /// <inheritdoc />
    public async Task GenerateDueAsync(CancellationToken ct = default)
    {
        var today = InstanceCalendarHelper.GetDate(timeProvider.GetUtcNow(), instanceZone);
        var progress = await context.YearlyRecapProgress.SingleOrDefaultAsync(ct);
        if (progress is null)
        {
            var initialYear = Math.Max(today.Year, EarliestIssueYear);
            progress = new YearlyRecapProgress { FirstIssueYear = initialYear, NextIssueYear = initialYear };
            context.YearlyRecapProgress.Add(progress);
            await context.SaveChangesAsync(ct);
        }

        var firstYear = progress.FirstIssueYear;
        for (var year = progress.NextIssueYear; year <= today.Year; year++)
        {
            var end = FirstFriday(year);
            if (today < end)
                return;

            var start = year == firstYear ? new DateOnly(year - 1, 12, 1) : FirstFriday(year - 1);
            await GenerateIssueAsync(year, start, end, today, ct);
            progress = await context.YearlyRecapProgress.SingleAsync(ct);
            progress.NextIssueYear = year + 1;
            await context.SaveChangesAsync(ct);
        }
    }

    private async Task GenerateIssueAsync(int year, DateOnly start, DateOnly end, DateOnly today, CancellationToken ct)
    {
        var startUtc = instanceZone.AtStartOfDay(LocalDate.FromDateOnly(start)).ToDateTimeUtc();
        var endUtc = instanceZone.AtStartOfDay(LocalDate.FromDateOnly(end)).ToDateTimeUtc();
        var missingOwners = EligibleOwners(endUtc).AsNoTracking()
            .Where(user => !context.UserRecaps.Any(recap => recap.UserId == user.Id && recap.Year == year))
            .OrderBy(user => user.Id).Select(user => user.Id).Take(BatchSize);

        while (true)
        {
            var batch = await missingOwners.ToArrayAsync(ct);
            if (batch.Length == 0)
                return;

            foreach (var ownerId in batch)
            {
                await SaveRecapAsync(ownerId, year, start, end, today, startUtc, endUtc, ct);
                context.ChangeTracker.Clear();
            }
        }
    }

    private IQueryable<User> EligibleOwners(DateTime endUtc) =>
        context.Users.Where(user => user.DeletedAt == null && user.CreatedAt < endUtc);

    private async Task SaveRecapAsync(long ownerId, int year, DateOnly start, DateOnly end, DateOnly today,
        DateTime startUtc, DateTime endUtc, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var owner = await EligibleOwners(endUtc).SingleOrDefaultAsync(user => user.Id == ownerId, ct);
        if (owner is null || await context.UserRecaps.AnyAsync(recap => recap.UserId == ownerId && recap.Year == year, ct))
            return;

        await UserTrackingHelper.TrackForWriteAsync(context, owner, ct);
        var metrics = await CalculateAsync(ownerId, start, end, today, startUtc, endUtc, ct);
        var recap = new UserRecap
        {
            UserId = ownerId,
            Year = year,
            PeriodStartDate = start,
            PeriodEndDateExclusive = end,
            GeneratedAt = timeProvider.GetUtcNow().UtcDateTime,
            Metrics = metrics.ToSnapshotJson(),
        };
        context.UserRecaps.Add(recap);
        await context.SaveChangesAsync(ct);
        await notifications.CreateAsync(new CreateNotificationRequest
        {
            RecipientId = ownerId,
            Kind = NotificationKind.YearlyRecapReady,
            Title = StringConstants.YearlyRecapReadyTitle,
            Description = StringConstants.YearlyRecapReadyDescription,
            Context = new NotificationContext { RecapId = recap.Id, Year = year },
        }, transaction, ct);
        await transaction.CommitAsync(ct);
    }

    private async Task<RecapMetricsResponse> CalculateAsync(long ownerId, DateOnly start, DateOnly end, DateOnly today,
        DateTime startUtc, DateTime endUtc, CancellationToken ct)
    {
        var campaigns = context.CampaignParticipants.Where(participant => participant.UserId == ownerId)
            .Select(participant => participant.CampaignId);
        var sessions = await context.CampaignSessions.AsNoTracking()
            .Where(session => session.Date >= start && session.Date < end && campaigns.Contains(session.CampaignId))
            .Select(context.SessionProjection(today))
            .Where(row => row.Status == CampaignSessionStatus.Held && row.CoveredUserIds.Contains(ownerId))
            .Select(row => new
            {
                Date = row.Session.Date!.Value,
                row.Session.Campaign.GameId,
                row.Session.CampaignId,
                row.MasterUserId,
                row.CoveredUserIds,
            }).ToArrayAsync(ct);

        var games = sessions.GroupBy(session => session.GameId).Select(group => (group.Key, group.LongCount())).ToArray();
        var playedCampaigns = sessions.GroupBy(session => session.CampaignId).Select(group => (group.Key, group.LongCount()))
            .ToArray();
        var gameIds = games.Select(game => game.Key).ToArray();
        var tags = await context.GameTags.AsNoTracking().Where(tag => gameIds.Contains(tag.GameId))
            .GroupBy(tag => tag.Value).Select(group => new { Tag = group.Key, Count = group.Select(t => t.GameId).Distinct().LongCount() })
            .ToArrayAsync(ct);
        var coPlayers = sessions.SelectMany(session => session.CoveredUserIds).Where(id => id != ownerId)
            .GroupBy(id => id).Select(group => (group.Key, group.LongCount())).ToArray();
        var masters = sessions.Where(session => session.MasterUserId is { } id && id != ownerId
                && session.CoveredUserIds.Contains(id))
            .GroupBy(session => session.MasterUserId!.Value).Select(group => (group.Key, group.LongCount()));
        var masterCount = sessions.LongCount(session => session.MasterUserId == ownerId);

        var favorites = await context.UserFavoriteGames.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).AsNoTracking()
            .Where(entry => entry.UserId == ownerId && entry.AddedAt >= startUtc && entry.AddedAt < endUtc)
            .Select(entry => entry.GameId).Distinct().LongCountAsync(ct);
        var wishlist = await context.UserWishlistGames.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).AsNoTracking()
            .Where(entry => entry.UserId == ownerId && entry.AddedAt >= startUtc && entry.AddedAt < endUtc)
            .Select(entry => entry.GameId).Distinct().LongCountAsync(ct);
        var reviews = await context.Reviews.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).AsNoTracking()
            .LongCountAsync(review => review.AuthorId == ownerId && review.CreatedAt >= startUtc && review.CreatedAt < endUtc, ct);

        return new RecapMetricsResponse
        {
            PlayActivity = new RecapPlayActivityResponse
            {
                SessionCount = sessions.LongLength,
                GameCount = games.LongLength,
                CampaignCount = playedCampaigns.LongLength,
                TopGames = Rank(games, 3, (id, count, position) => new RecapRankResponse
                { GameId = id, Count = count, Position = position }),
                TopCampaigns = Rank(playedCampaigns, 3, (id, count, position) => new RecapRankResponse
                { CampaignId = id, Count = count, Position = position }),
                TopTags = Rank(tags.Select(tag => (tag.Tag, tag.Count)), 5, (tag, count, position) => new RecapRankResponse
                { Tag = tag, Count = count, Position = position }, StringComparer.Ordinal),
            },
            SessionRoles = new RecapSessionRolesResponse
            {
                MasterSessionCount = masterCount,
                PlayerSessionCount = sessions.LongLength - masterCount,
                TopMasters = Rank(masters, 3, (id, count, position) => new RecapRankResponse
                { UserId = id, Count = count, Position = position }),
            },
            SharedPlay = new RecapSharedPlayResponse
            {
                CoPlayerCount = coPlayers.LongLength,
                TopCoPlayers = Rank(coPlayers, 3, (id, count, position) => new RecapRankResponse
                { UserId = id, Count = count, Position = position }),
            },
            CalendarActivity = CalendarActivity(sessions.Select(session => session.Date).ToArray(), start, end),
            CatalogInterests = new RecapCatalogInterestsResponse { FavoriteAdditionCount = favorites, WishlistAdditionCount = wishlist },
            Reviews = new RecapReviewsResponse { ReviewCount = reviews },
        };
    }

    private static DateOnly FirstFriday(int year)
    {
        var first = new DateOnly(year, 12, 1);
        return first.AddDays(((int)DayOfWeek.Friday - (int)first.DayOfWeek + 7) % 7);
    }

    private static RecapRankResponse[] Rank<T>(IEnumerable<(T Key, long Count)> values, int maxPositions,
        Func<T, long, int, RecapRankResponse> map, IComparer<T>? comparer = null) => values
        .OrderByDescending(value => value.Count).ThenBy(value => value.Key, comparer)
        .GroupBy(value => value.Count).Take(maxPositions)
        .SelectMany((group, index) => group.Select(value => map(value.Key, value.Count, index + 1))).ToArray();

    private static RecapCalendarActivityResponse CalendarActivity(DateOnly[] dates, DateOnly start, DateOnly end)
    {
        var counts = dates.GroupBy(date => (date.Year, date.Month)).ToDictionary(group => group.Key, group => group.LongCount());
        var monthly = new List<RecapMonthlySessionsResponse>();
        for (var month = new DateOnly(start.Year, start.Month, 1); month < end; month = month.AddMonths(1))
            monthly.Add(new RecapMonthlySessionsResponse
            {
                Year = month.Year,
                Month = month.Month,
                SessionCount = counts.GetValueOrDefault((month.Year, month.Month)),
            });

        var peak = monthly.Max(month => month.SessionCount);
        var longest = 0L;
        var streak = 0L;
        int? previousWeek = null;
        foreach (var week in dates.Select(date => date.DayNumber - (((int)date.DayOfWeek + 6) % 7)).Distinct().Order())
        {
            streak = week - previousWeek == 7 ? streak + 1 : 1;
            longest = Math.Max(longest, streak);
            previousWeek = week;
        }

        return new RecapCalendarActivityResponse
        {
            MonthlySessions = monthly,
            MostActiveMonths = monthly.Where(month => peak > 0 && month.SessionCount == peak)
                .Select(month => new RecapMonthResponse { Year = month.Year, Month = month.Month }).ToArray(),
            ActiveMonthCount = counts.Count,
            AverageSessionsPerWeek = dates.LongLength * 7m / (end.DayNumber - start.DayNumber),
            LongestWeekStreak = longest,
        };
    }
}
