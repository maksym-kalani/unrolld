using System.Data;
using Microsoft.EntityFrameworkCore;
using NodaTime;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Data;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public sealed class CampaignService(AppDbContext context, IAuthContext authContext, TimeProvider timeProvider,
    DateTimeZone instanceZone) : ICampaignService
{
    private static readonly SortMap<Campaign> SortMap =
        new SortMap<Campaign>(nameof(Campaign.Name), SortDirection.Asc, campaign => campaign.Id)
            .Add(nameof(Campaign.Name), campaign => campaign.Name)
            .Add(nameof(Campaign.CreatedAt), campaign => campaign.CreatedAt);

    /// <inheritdoc />
    public async Task<CampaignResponse> CreateAsync(CreateCampaignRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var creatorId = authContext.GetUserIdOrThrow();
        var stamp = authContext.SecurityStamp ?? throw new AuthenticationException(StringConstants.AuthenticationRequired);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var creator = await AccountEligibilityHelper.LoadAsync(context, creatorId, stamp,
                timeProvider.GetUtcNow().UtcDateTime, ct);
            try
            {
                await UserTrackingHelper.TrackForWriteAsync(context, creator, ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync(ct);
                continue;
            }

            var gameId = request.GameId!.Value;
            await GameTrackingHelper.TrackForWriteAsync(context, gameId, ct);
            var instant = timeProvider.GetUtcNow();
            var now = instant.UtcDateTime;
            now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
            var date = Instant.FromDateTimeOffset(instant).InZone(instanceZone).Date.ToDateOnly();
            var campaign = new Campaign
            {
                Id = Guid.NewGuid(),
                Name = request.Name,
                GameId = gameId,
                CreatorUserId = creatorId,
                IsOneshot = request.IsOneshot!.Value,
                Status = CampaignStatus.Ongoing,
                CreatedAt = now,
                Participants =
                {
                    new CampaignParticipant
                    {
                        Id = Guid.NewGuid(),
                        UserId = creatorId,
                        Periods =
                        {
                            new CampaignParticipationPeriod { Id = Guid.NewGuid(), StartedOn = date, StartedAt = now },
                        },
                    },
                },
                MasterAssignments =
                {
                    new CampaignMasterAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = creatorId,
                        StartedOn = date,
                        StartedAt = now,
                    },
                },
            };
            context.Campaigns.Add(campaign);
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return campaign.ToResponse();
        }

        throw new ConflictException(StringConstants.AccountChangedConcurrently);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<CampaignResponse>> QueryAsync(CampaignQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var query = context.Campaigns.AsNoTracking();
        if (PostgresLikePattern.ForLiteralSubstring(request.Name) is { } pattern)
            query = query.Where(campaign => EF.Functions.ILike(campaign.Name, pattern, PostgresLikePattern.EscapeCharacter));
        if (request.GameId is { } gameId)
            query = query.Where(campaign => campaign.GameId == gameId);
        if (request.Status is { } status)
            query = query.Where(campaign => campaign.Status == status);
        if (!string.IsNullOrWhiteSpace(request.MemberUserId))
            query = query.Where(campaign => campaign.Participants.Any(participant =>
                participant.UserId == request.MemberUserId && participant.Periods.Any(period => period.EndedAt == null)));

        return await query.ToPagedResponseAsync(request, SortMap, campaign => campaign.ToResponse(), ct);
    }

    /// <inheritdoc />
    public async Task<CampaignDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var games = context.Games.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]);
        var result = await context.Campaigns.AsNoTracking()
            .Include(campaign => campaign.Participants).ThenInclude(participant => participant.Periods)
            .Include(campaign => campaign.MasterAssignments)
            .Include(campaign => campaign.Completions)
            .AsSplitQuery()
            .Where(campaign => campaign.Id == id)
            .Select(campaign => new
            {
                Campaign = campaign,
                IsGameAvailable = games.Any(game => game.Id == campaign.GameId && game.DeletedAt == null),
            })
            .SingleOrDefaultAsync(ct);
        await transaction.CommitAsync(ct);
        return result?.Campaign.ToDetailResponse(result.IsGameAvailable);
    }
}
