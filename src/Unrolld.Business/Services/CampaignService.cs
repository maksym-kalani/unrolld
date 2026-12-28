using Microsoft.EntityFrameworkCore;
using NodaTime;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Data;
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
                            new CampaignParticipationPeriod
                            {
                                Id = Guid.NewGuid(),
                                StartedOn = date,
                                StartedAt = now,
                                StartedByUserId = creatorId,
                                StartCause = CampaignHistoryCause.CampaignCreation,
                            },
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
                        StartedByUserId = creatorId,
                        StartCause = CampaignHistoryCause.CampaignCreation,
                    },
                },
            };
            context.Campaigns.Add(campaign);
            context.CampaignLifecycleChanges.Add(new CampaignLifecycleChange
            {
                Id = Guid.NewGuid(),
                CampaignId = campaign.Id,
                ActorUserId = creatorId,
                Kind = CampaignLifecycleChangeKind.Created,
                EffectiveOn = date,
                RecordedAt = now,
                NewIsOneshot = campaign.IsOneshot,
            });
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return campaign.ToResponse(creatorId, [creatorId]);
        }

        throw new ConflictException(StringConstants.AccountChangedConcurrently);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<CampaignResponse>> QueryAsync(CampaignQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var query = context.Campaigns.AsNoTracking().AsSingleQuery();
        if (request.Id is { } id)
            query = query.Where(campaign => campaign.Id == id);
        if (PostgresLikePattern.ForLiteralSubstring(request.Name) is { } pattern)
            query = query.Where(campaign => EF.Functions.ILike(campaign.Name, pattern, PostgresLikePattern.EscapeCharacter));
        if (request.GameId is { } gameId)
            query = query.Where(campaign => campaign.GameId == gameId);
        if (request.Status is { } status)
            query = query.Where(campaign => campaign.Status == status);
        if (!string.IsNullOrWhiteSpace(request.MemberUserId))
            query = query.Where(campaign => campaign.Participants.Any(participant =>
                participant.UserId == request.MemberUserId && participant.Periods.Any(period => period.EndedAt == null)));

        return await query.ToPagedResponseAsync(request, SortMap, campaign => new CampaignCurrentRow
        {
            Campaign = campaign,
            MasterUserId = campaign.MasterAssignments.Where(assignment => assignment.EndedAt == null)
                .Select(assignment => assignment.UserId).SingleOrDefault(),
            UserIds = campaign.Participants.Where(participant => participant.Periods.Any(period => period.EndedAt == null))
                .OrderBy(participant => participant.Id).Select(participant => participant.UserId).ToList(),
        }, result => result.Campaign.ToResponse(result.MasterUserId, result.UserIds), ct);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<CampaignHistoryItem>?> GetHistoryAsync(Guid id, CampaignHistoryQueryRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var page = new PagedRequest { Page = request.Page, PageSize = request.PageSize };
        var result = await CampaignHistoryQuery.ForCampaign(context, id)
            .ToPagedResponseAsync(page, query => query.OrderByDescending(item => item.EffectiveOn)
                .ThenByDescending(item => item.RecordedAt).ThenBy(item => item.Source).ThenBy(item => item.SourceId)
                .ThenBy(item => item.IsEnd), item => item, item => item.ToResponse(), ct);
        return result.TotalCount > 0 || await context.Campaigns.AnyAsync(campaign => campaign.Id == id, ct)
            ? result
            : null;
    }
}
