using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using NodaTime;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Business.Models.Users;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Fact = Unrolld.Business.Models.Campaign.CampaignHistoryFact;
using Source = Unrolld.Business.Models.Campaign.CampaignHistorySource;

namespace Unrolld.Business.Services;

public sealed class CampaignService(AppDbContext context, IAuthContext authContext, TimeProvider timeProvider,
    DateTimeZone instanceZone, INotificationsService notifications, IStoredFileService files,
    ILogger<CampaignService> logger) : ICampaignService
{
    private const int ParticipantLimit = 25;
    private const int UpcomingSessionReserve = 3;
    private const int GenerationPageSize = 50;

    private static readonly SortMap<Campaign> SortMap =
        new SortMap<Campaign>(nameof(Campaign.Name), SortDirection.Asc, campaign => campaign.Id)
            .Add(nameof(Campaign.Name), campaign => campaign.Name)
            .Add(nameof(Campaign.CreatedAt), campaign => campaign.CreatedAt);

    private static readonly Expression<Func<CampaignCharacter, CampaignCharacterRow>> CharacterProjection = character =>
        new CampaignCharacterRow
        {
            Character = character,
            UserId = character.Participant.UserId,
            IsActive = character.ActivityPeriods.Any(period => period.EndedAt == null),
        };

    /// <inheritdoc />
    public async Task<CampaignResponse> CreateAsync(CreateCampaignRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var creatorId = authContext.GetUserIdOrThrow();
        var stamp = authContext.SecurityStamp ?? throw new AuthenticationException(StringConstants.AuthenticationRequired);
        var weekdays = request.Schedule is { } schedule ? NormalizeWeekdays(schedule.Weekdays) : null;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var instant = timeProvider.GetUtcNow();
            var date = InstanceCalendarHelper.GetDate(instant, instanceZone);
            RequireSessionDateOnOrAfterCreation(request.OneshotSessionDate, date);
            DateOnly? trackingStart = weekdays is null ? null : request.Schedule!.TrackingStartDate ?? date;
            RequireTrackingStartOnOrAfterCreation(trackingStart, date);
            var reserve = trackingStart is { } start ? RequiredScheduleDates(start, date, weekdays!, [], ct) : [];
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var creator = await UserEligibilityHelper.LoadAsync(context, creatorId, stamp,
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
            var now = instant.UtcDateTime;
            now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
            var campaign = new Campaign
            {
                Name = request.Name,
                GameId = gameId,
                CreatorUserId = creatorId,
                IsOneshot = request.IsOneshot!.Value,
                Status = CampaignStatus.Ongoing,
                CreatedAt = now,
                TrackingStartDate = trackingStart,
                Participants =
                {
                    new CampaignParticipant
                    {
                        UserId = creatorId,
                        Periods =
                        {
                            new CampaignParticipationPeriod
                            {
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
                Campaign = campaign,
                ActorUserId = creatorId,
                Kind = CampaignLifecycleChangeKind.Created,
                EffectiveOn = date,
                RecordedAt = now,
                NewIsOneshot = campaign.IsOneshot,
            });
            if (campaign.IsOneshot)
                AddSession(campaign, request.OneshotSessionDate);
            else
                AddScheduleRevision(campaign, date, 1, weekdays!);
            await context.SaveChangesAsync(ct);
            if (reserve.Length != 0)
                await RecordSessionsAsync(campaign, reserve, transaction, ct);
            await transaction.CommitAsync(ct);
            return campaign.ToResponse(creatorId, [creatorId], weekdays);
        }

        throw new ConflictException(StringConstants.AccountChangedConcurrently);
    }

    /// <inheritdoc />
    public async Task LeaveAsync(long id, CancellationToken ct = default)
    {
        var actorId = authContext.GetUserIdOrThrow();
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            RequireNotEndedCampaign(campaign);
            if (campaign.MasterAssignments.Single().UserId == actorId)
                throw new ConflictException(StringConstants.CampaignMasterMustTransfer);

            var recipients = await CoordinateGroupWriteAsync(campaign, actor, ct);
            await EndParticipationAsync(GetParticipant(campaign, actorId), actorId, CampaignHistoryCause.VoluntaryDeparture, ct);
            await NotifyAsync(transaction, recipients, NotificationKind.CampaignParticipantLeft,
                StringConstants.CampaignParticipantLeftTitle, StringConstants.CampaignParticipantLeftDescription,
                new NotificationContext { ActorUserId = actorId, CampaignId = id }, ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task RemoveParticipantAsync(long id, long userId, CancellationToken ct = default)
    {
        RequestValidationHelper.ValidateId(userId);
        var actorId = authContext.GetUserIdOrThrow();
        if (actorId == userId)
            throw new BusinessValidationException(StringConstants.CampaignCannotRemoveSelf);

        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            var master = RequireCampaignManager(campaign, actorId);
            RequireNotEndedCampaign(campaign);
            var participant = GetParticipant(campaign, userId);
            if (userId == campaign.CreatorUserId || userId == master.UserId)
                throw new ConflictException(StringConstants.CampaignCannotRemoveProtectedParticipant);

            var recipients = await CoordinateGroupWriteAsync(campaign, actor, ct);
            await EndParticipationAsync(participant, actorId, CampaignHistoryCause.Removal, ct);
            await NotifyAsync(transaction, recipients, NotificationKind.CampaignParticipantRemoved,
                StringConstants.CampaignParticipantRemovedTitle, StringConstants.CampaignParticipantRemovedDescription,
                new NotificationContext { ActorUserId = actorId, CampaignId = id, ParticipantUserId = userId }, ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task TransferMasterAsync(long id, TransferCampaignMasterRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var actorId = authContext.GetUserIdOrThrow();
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            var master = RequireCampaignManager(campaign, actorId);
            RequireNotEndedCampaign(campaign);
            var newMaster = GetParticipant(campaign, request.UserId);
            if (newMaster.UserId == master.UserId)
                throw new ConflictException(StringConstants.CampaignAlreadyMaster);

            var recipients = await CoordinateGroupWriteAsync(campaign, actor, ct);
            var instant = timeProvider.GetUtcNow();
            var date = InstanceCalendarHelper.GetDate(instant, instanceZone);
            EndAssignment(master, actorId, date, instant.UtcDateTime);
            await context.SaveChangesAsync(ct);
            AddMasterAssignment(master, newMaster.UserId, actorId, date, instant.UtcDateTime, CampaignHistoryCause.ManualTransfer);
            await context.SaveChangesAsync(ct);
            await NotifyMasterChangeAsync(transaction, recipients, master, newMaster.UserId, actorId, ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task<CampaignResponse> UpdateStatusAsync(long id, UpdateCampaignStatusRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var status = Enum.Parse<CampaignStatus>(request.Status);
        var actorId = authContext.GetUserIdOrThrow();
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            var master = RequireCampaignManager(campaign, actorId);
            var previousStatus = campaign.Status;
            if (status == previousStatus)
                throw new BusinessValidationException(StringConstants.CampaignStatusUnchanged);
            if (status == CampaignStatus.Paused)
                RequireNotEndedCampaign(campaign);

            var userIds = campaign.Participants.OrderBy(participant => participant.Id)
                .Select(participant => participant.UserId).ToArray();
            var recipients = status == CampaignStatus.Ended ? userIds.Where(userId => userId != actorId).ToArray() : [];
            await CoordinateAccountsAsync(recipients, actor, ct);
            var instant = timeProvider.GetUtcNow();
            var date = InstanceCalendarHelper.GetDate(instant, instanceZone);
            campaign.Status = status;
            await context.SaveChangesAsync(ct);

            if (status == CampaignStatus.Ended)
            {
                await CompleteCampaignAsync(campaign, actorId, date, instant.UtcDateTime, previousStatus,
                    CampaignHistoryCause.ManualCompletion, ct);
                await NotifyAsync(transaction, recipients, NotificationKind.CampaignCompleted,
                    StringConstants.CampaignCompletedTitle, StringConstants.CampaignCompletedDescription,
                    new NotificationContext { ActorUserId = actorId, CampaignId = id }, ct);
            }
            else
            {
                AddStatusChange(campaign, previousStatus, actorId, date, instant.UtcDateTime);
            }

            await context.SaveChangesAsync(ct);
            var weekdays = campaign.TrackingStartDate is null ? null : (await LatestScheduleAsync(id, ct))?.Weekdays;
            await transaction.CommitAsync(ct);
            return campaign.ToResponse(master.UserId, userIds, weekdays);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    private void AddStatusChange(Campaign campaign, CampaignStatus previousStatus, long actorId, DateOnly date,
        DateTime recordedAt)
    {
        context.CampaignLifecycleChanges.Add(new CampaignLifecycleChange
        {
            CampaignId = campaign.Id,
            ActorUserId = actorId,
            EffectiveOn = date,
            RecordedAt = recordedAt,
            Kind = campaign.Status switch
            {
                CampaignStatus.Paused => CampaignLifecycleChangeKind.Paused,
                _ when previousStatus == CampaignStatus.Paused => CampaignLifecycleChangeKind.Resumed,
                _ => CampaignLifecycleChangeKind.Reactivated,
            },
        });
    }

    private Task<User> LoadActorAsync(long actorId, DateTime now, CancellationToken ct)
    {
        var stamp = authContext.SecurityStamp ?? throw new AuthenticationException(StringConstants.AuthenticationRequired);
        return UserEligibilityHelper.LoadAsync(context, actorId, stamp, now, ct);
    }

    private async Task<(Campaign Campaign, User Actor)> LoadGroupAsync(long id, long actorId, CancellationToken ct)
    {
        var actor = await LoadActorAsync(actorId, timeProvider.GetUtcNow().UtcDateTime, ct);
        var campaign = await WithActiveMembership()
            .SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new NotFoundException(StringConstants.CampaignNotFound);
        if (!campaign.Participants.Any(participant => participant.UserId == actorId))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        return (campaign, actor);
    }

    private static CampaignMasterAssignment RequireCampaignManager(Campaign campaign, long actorId)
    {
        var master = campaign.MasterAssignments.Single();
        if (actorId != campaign.CreatorUserId && actorId != master.UserId)
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        return master;
    }

    private static CampaignParticipant GetParticipant(Campaign campaign, long userId) =>
        campaign.Participants.SingleOrDefault(participant => participant.UserId == userId)
            ?? throw new NotFoundException(StringConstants.CampaignParticipantNotFound);

    private async Task<long[]> CoordinateGroupWriteAsync(Campaign campaign, User actor, CancellationToken ct)
    {
        var recipients = campaign.Participants.Select(participant => participant.UserId)
            .Where(userId => userId != actor.Id).ToArray();
        await CoordinateAccountsAsync(recipients, actor, ct);
        await AdvanceCampaignVersionsAsync([campaign], ct);
        return recipients;
    }

    private async Task EndParticipationAsync(CampaignParticipant participant, long actorId, CampaignHistoryCause cause,
        CancellationToken ct)
    {
        var instant = timeProvider.GetUtcNow();
        var date = InstanceCalendarHelper.GetDate(instant, instanceZone);
        var now = instant.UtcDateTime;
        EndPeriod(participant.Periods.Single(), actorId, date, now, cause);
        await EndCharacterActivityAsync([participant.Id], date, now, ct);
        await context.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task SendInvitationAsync(long id, SendCampaignInvitationRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var actorId = authContext.GetUserIdOrThrow();
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            RequireCampaignManager(campaign, actorId);
            RequireNotEndedCampaign(campaign);
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var target = await context.VisibleDirectoryUsers(now).SingleOrDefaultAsync(user => user.Id == request.UserId, ct)
                ?? throw new NotFoundException(StringConstants.AccountNotFound);
            if (campaign.Participants.Any(participant => participant.UserId == target.Id))
                throw new ConflictException(StringConstants.CampaignAlreadyParticipating);

            await CoordinateAccountsAsync([target.Id], actor, ct);
            await AdvanceCampaignVersionsAsync([campaign], ct);
            if (await context.CampaignInvitations.AnyAsync(invitation => invitation.CampaignId == id
                    && invitation.RecipientUserId == target.Id && invitation.Decision == null, ct))
                throw new ConflictException(StringConstants.CampaignInvitationAlreadyPending);

            var invitation = new CampaignInvitation
            {
                CampaignId = id,
                SenderUserId = actorId,
                RecipientUserId = target.Id,
                CreatedAt = now,
            };
            context.CampaignInvitations.Add(invitation);
            await context.SaveChangesAsync(ct);
            await NotifyAsync(transaction, [target.Id], NotificationKind.InvitationReceived,
                StringConstants.InvitationReceivedTitle, StringConstants.InvitationReceivedDescription,
                new NotificationContext { ActorUserId = actorId, CampaignId = id, InvitationId = invitation.Id }, ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task RespondToInvitationAsync(long id, RespondToCampaignInvitationRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var actorId = authContext.GetUserIdOrThrow();
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var instant = timeProvider.GetUtcNow();
            var actor = await LoadActorAsync(actorId, instant.UtcDateTime, ct);
            var invitation = await context.CampaignInvitations.SingleOrDefaultAsync(item => item.Id == id
                && item.RecipientUserId == actorId, ct) ?? throw new NotFoundException(StringConstants.CampaignInvitationNotFound);
            if (invitation.Decision is not null)
                throw new ConflictException(StringConstants.CampaignInvitationAlreadyAnswered);

            await CoordinateAccountsAsync([invitation.SenderUserId], actor, ct);
            var accept = request.Decision == RespondToCampaignInvitationRequest.Accept;
            if (accept)
                await JoinAsync(invitation.CampaignId, actorId, instant, transaction, ct);

            invitation.Decision = accept ? CampaignInvitationDecision.Accepted : CampaignInvitationDecision.Declined;
            await NotifyAsync(transaction, [invitation.SenderUserId],
                accept ? NotificationKind.InvitationAccepted : NotificationKind.InvitationDeclined,
                accept ? StringConstants.InvitationAcceptedTitle : StringConstants.InvitationDeclinedTitle,
                accept ? StringConstants.InvitationAcceptedDescription : StringConstants.InvitationDeclinedDescription,
                new NotificationContext { ActorUserId = actorId, CampaignId = invitation.CampaignId, InvitationId = id }, ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public Task<PagedResponse<CampaignInvitationResponse>> QueryInvitationsAsync(CampaignInvitationQueryRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var recipientId = authContext.GetUserIdOrThrow();
        var page = new PagedRequest { Page = request.Page, PageSize = request.PageSize };
        var visibleSenders = context.VisibleDirectoryUsers(timeProvider.GetUtcNow().UtcDateTime);
        return context.CampaignInvitations.AsNoTracking()
            .Where(invitation => invitation.RecipientUserId == recipientId && invitation.Decision == null)
            .ToPagedResponseAsync(page, query => query.OrderByDescending(invitation => invitation.CreatedAt)
                .ThenBy(invitation => invitation.Id), CampaignInvitationMapper.Project(visibleSenders), item => item, ct);
    }

    /// <inheritdoc />
    public async Task JoinAsync(long id, long userId, DateTimeOffset acceptedAt, IDbContextTransaction transaction,
        CancellationToken ct)
    {
        RequestValidationHelper.ValidateId(userId);
        RequireCurrentTransaction(transaction);

        try
        {
            var campaign = await context.Campaigns.SingleOrDefaultAsync(item => item.Id == id, ct)
                ?? throw new NotFoundException(StringConstants.CampaignNotFound);
            RequireNotEndedCampaign(campaign);

            var activeParticipants = context.CampaignParticipants.Where(participant => participant.CampaignId == id
                && participant.Periods.Any(period => period.EndedAt == null));
            if (await activeParticipants.AnyAsync(participant => participant.UserId == userId, ct))
                throw new ConflictException(StringConstants.CampaignAlreadyParticipating);
            if (await activeParticipants.CountAsync(ct) >= ParticipantLimit)
                throw new ConflictException(StringConstants.CampaignFull);

            await AdvanceCampaignVersionsAsync([campaign], ct);
            var participant = await context.CampaignParticipants.SingleOrDefaultAsync(
                item => item.CampaignId == id && item.UserId == userId, ct);
            if (participant is null)
            {
                participant = new CampaignParticipant { CampaignId = id, UserId = userId };
                context.CampaignParticipants.Add(participant);
            }

            participant.Periods.Add(new CampaignParticipationPeriod
            {
                StartedOn = InstanceCalendarHelper.GetDate(acceptedAt, instanceZone),
                StartedAt = acceptedAt.UtcDateTime,
                StartedByUserId = userId,
                StartCause = CampaignHistoryCause.InvitationAccepted,
            });
            await context.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task EndParticipationForDeletedUserAsync(long userId, long actorId, DateTimeOffset deletedAt,
        IDbContextTransaction transaction, CancellationToken ct)
    {
        RequestValidationHelper.ValidateId(userId);
        RequestValidationHelper.ValidateId(actorId);
        RequireCurrentTransaction(transaction);
        var campaigns = await WithActiveMembership()
            .Where(campaign => campaign.Participants.Any(participant => participant.UserId == userId
                && participant.Periods.Any(period => period.EndedAt == null)))
            .OrderBy(campaign => campaign.Id).ToListAsync(ct);
        if (campaigns.Count == 0)
            return;

        var changes = campaigns.Select(campaign =>
        {
            var master = campaign.MasterAssignments.Single();
            var remaining = campaign.Participants.Where(participant => participant.UserId != userId).ToArray();
            var successor = master.UserId == userId ? SelectSuccessor(campaign.CreatorUserId, remaining) : null;
            var recipients = successor is null ? [] : remaining.Select(participant => participant.UserId)
                .Where(id => id != actorId).ToArray();
            return (Campaign: campaign, Master: master, Successor: successor, Recipients: recipients);
        }).ToList();
        await CoordinateAccountsAsync(changes.SelectMany(change => change.Recipients), null, ct);
        await AdvanceCampaignVersionsAsync(campaigns, ct);

        var date = InstanceCalendarHelper.GetDate(deletedAt, instanceZone);
        var now = deletedAt.UtcDateTime;
        var participantIds = campaigns.Select(campaign => GetParticipant(campaign, userId).Id).ToArray();
        await EndCharacterActivityAsync(participantIds, date, now, ct);
        foreach (var (campaign, master, successor, _) in changes)
        {
            EndPeriod(GetParticipant(campaign, userId).Periods.Single(), actorId, date, now, CampaignHistoryCause.AccountDeletion);
            if (master.UserId != userId)
                continue;

            EndAssignment(master, actorId, date, now);
            if (successor is not null)
            {
                await context.SaveChangesAsync(ct);
                AddMasterAssignment(master, successor.Value, actorId, date, now, CampaignHistoryCause.AccountDeletionSuccession);
            }
            else if (campaign.Status != CampaignStatus.Ended)
            {
                await CompleteCampaignAsync(campaign, actorId, date, now, campaign.Status,
                    CampaignHistoryCause.LastParticipantAccountDeletion, ct);
                campaign.Status = CampaignStatus.Ended;
            }
        }

        await context.SaveChangesAsync(ct);
        foreach (var (_, master, successor, recipients) in changes)
            if (successor is not null)
                await NotifyMasterChangeAsync(transaction, recipients, master, successor.Value, actorId, ct);
    }

    private static long? SelectSuccessor(long creatorId, CampaignParticipant[] remaining)
    {
        if (remaining.Length == 0)
            return null;
        if (remaining.Any(participant => participant.UserId == creatorId))
            return creatorId;

        var earliest = remaining.Min(participant => participant.Periods.Single().StartedOn);
        var candidates = remaining.Where(participant => participant.Periods.Single().StartedOn == earliest).ToArray();
        return candidates[Random.Shared.Next(candidates.Length)].UserId;
    }

    private IQueryable<Campaign> WithActiveMembership() => context.Campaigns
        .Include(campaign => campaign.Participants.Where(participant => participant.Periods.Any(period => period.EndedAt == null)))
            .ThenInclude(participant => participant.Periods.Where(period => period.EndedAt == null))
        .Include(campaign => campaign.MasterAssignments.Where(assignment => assignment.EndedAt == null))
        .AsSingleQuery();

    private Task<int> AdvanceCampaignVersionsAsync(IEnumerable<Campaign> campaigns, CancellationToken ct)
    {
        foreach (var campaign in campaigns)
            context.Entry(campaign).Property(item => item.Status).IsModified = true;
        return context.SaveChangesAsync(ct);
    }

    private void RequireCurrentTransaction(IDbContextTransaction transaction)
    {
        if (context.Database.CurrentTransaction is not { } active || !ReferenceEquals(active, transaction))
            throw new InvalidOperationException("Campaign operations require the current database transaction.");
    }

    private async Task CoordinateAccountsAsync(IEnumerable<long> recipients, User? actor, CancellationToken ct)
    {
        try
        {
            await UserTrackingHelper.TrackForWriteAsync(context, recipients, actor, ct);
        }
        catch (NotFoundException)
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    private async Task CompleteCampaignAsync(Campaign campaign, long actorId, DateOnly date, DateTime now,
        CampaignStatus previousStatus, CampaignHistoryCause cause, CancellationToken ct)
    {
        context.CampaignCompletions.Add(new CampaignCompletion
        {
            CampaignId = campaign.Id,
            ActorUserId = actorId,
            CompletedOn = date,
            RecordedAt = now,
            PreviousStatus = previousStatus,
            Cause = cause,
        });
        if (campaign.IsOneshot)
            return;

        var future = await SessionsForCampaign(campaign.Id).Where(session => session.Date > date).ToListAsync(ct);
        var earlierOccurrences = future.Where(session => session.ScheduledOn <= date)
            .Select(session => session.ScheduledOn!.Value).ToArray();
        await SkipOccurrencesAsync(campaign.Id, earlierOccurrences, ct);
        context.CampaignSessions.RemoveRange(future);
    }

    private static void EndPeriod(CampaignParticipationPeriod period, long actorId, DateOnly date, DateTime now,
        CampaignHistoryCause cause)
    {
        period.EndedOn = date;
        period.EndedAt = now;
        period.EndedByUserId = actorId;
        period.EndCause = cause;
    }

    private async Task EndCharacterActivityAsync(long[] participantIds, DateOnly date, DateTime now, CancellationToken ct)
    {
        var periods = await context.CampaignCharacterActivityPeriods
            .Where(period => period.EndedAt == null && participantIds.Contains(period.Character.CampaignParticipantId))
            .ToListAsync(ct);
        foreach (var period in periods)
            EndCharacterActivity(period, date, now);
    }

    private void StartCharacterActivity(CampaignCharacter character, DateTimeOffset instant) =>
        context.CampaignCharacterActivityPeriods.Add(new CampaignCharacterActivityPeriod
        {
            Character = character,
            StartedOn = InstanceCalendarHelper.GetDate(instant, instanceZone),
            StartedAt = instant.UtcDateTime,
        });

    private static void EndCharacterActivity(CampaignCharacterActivityPeriod period, DateOnly date, DateTime now)
    {
        period.EndedOn = date;
        period.EndedAt = now;
    }

    private static void EndAssignment(CampaignMasterAssignment assignment, long actorId, DateOnly date, DateTime now)
    {
        assignment.EndedOn = date;
        assignment.EndedAt = now;
        assignment.EndedByUserId = actorId;
    }

    private void AddMasterAssignment(CampaignMasterAssignment previous, long userId, long actorId, DateOnly date,
        DateTime now, CampaignHistoryCause cause)
    {
        context.CampaignMasterAssignments.Add(new CampaignMasterAssignment
        {
            CampaignId = previous.CampaignId,
            UserId = userId,
            StartedOn = date,
            StartedAt = now,
            StartedByUserId = actorId,
            StartCause = cause,
            PreviousAssignmentId = previous.Id,
        });
    }

    private Task NotifyMasterChangeAsync(IDbContextTransaction transaction, long[] recipients,
        CampaignMasterAssignment previous, long successorId, long actorId, CancellationToken ct) =>
        NotifyAsync(transaction, recipients, NotificationKind.CampaignMasterChanged,
            StringConstants.CampaignMasterChangedTitle, StringConstants.CampaignMasterChangedDescription,
            new NotificationContext
            {
                ActorUserId = actorId,
                CampaignId = previous.CampaignId,
                PreviousMasterUserId = previous.UserId,
                NewMasterUserId = successorId,
            }, ct);

    private async Task NotifyAsync(IDbContextTransaction transaction, long[] recipients, NotificationKind kind,
        string title, string description, NotificationContext details, CancellationToken ct)
    {
        foreach (var recipientId in recipients)
        {
            await notifications.CreateAsync(new CreateNotificationRequest
            {
                RecipientId = recipientId,
                Kind = kind,
                Title = title,
                Description = description,
                Context = details,
            }, transaction, ct);
        }
    }

    private static void RequireNotEndedCampaign(Campaign campaign)
    {
        if (campaign.Status == CampaignStatus.Ended)
            throw new ConflictException(StringConstants.CampaignEnded);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<CampaignCharacterResponse>> QueryCharactersAsync(long id,
        CampaignCharacterQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        if (!await context.Campaigns.AnyAsync(campaign => campaign.Id == id, ct))
            throw new NotFoundException(StringConstants.CampaignNotFound);

        var page = new PagedRequest { Page = request.Page, PageSize = request.PageSize };
        return await CharactersInCampaign(id).AsNoTracking()
            .ToPagedResponseAsync(page, query => query.OrderBy(character => character.Name).ThenBy(character => character.Id),
                CharacterProjection, row => row.Character.ToResponse(row.UserId, row.IsActive), ct);
    }

    /// <inheritdoc />
    public async Task<CampaignCharacterResponse> GetCharacterAsync(long id, long characterId, CancellationToken ct = default)
    {
        var row = await CharactersInCampaign(id).AsNoTracking().Where(character => character.Id == characterId)
            .Select(CharacterProjection).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException(StringConstants.CampaignCharacterNotFound);
        return row.Character.ToResponse(row.UserId, row.IsActive);
    }

    /// <inheritdoc />
    public async Task<CampaignCharacterResponse> CreateCharacterAsync(long id, CreateCampaignCharacterRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor, participant) = await LoadCharacterOwnerAsync(id, ct);
            await CoordinateAccountsAsync([], actor, ct);
            await AdvanceCampaignVersionsAsync([campaign], ct);

            var character = new CampaignCharacter
            {
                CampaignParticipantId = participant.Id,
                Name = request.Name,
            };
            context.CampaignCharacters.Add(character);
            if (request.IsActive)
                StartCharacterActivity(character, timeProvider.GetUtcNow());
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return character.ToResponse(actor.Id, request.IsActive);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task<CampaignCharacterResponse> UpdateCharacterAsync(long id, long characterId,
        UpdateCampaignCharacterRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (character, userId) = await LoadOwnedCharacterForWriteAsync(id, characterId, ct);
            var period = await context.CampaignCharacterActivityPeriods.SingleOrDefaultAsync(
                item => item.CharacterId == characterId && item.EndedAt == null, ct);
            var isActive = request.IsActive!.Value;
            if (isActive != (period is not null))
            {
                var instant = timeProvider.GetUtcNow();
                if (period is null)
                    StartCharacterActivity(character, instant);
                else
                    EndCharacterActivity(period, InstanceCalendarHelper.GetDate(instant, instanceZone), instant.UtcDateTime);
            }

            character.Name = request.Name;
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return character.ToResponse(userId, isActive);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task DeleteCharacterAsync(long id, long characterId, CancellationToken ct = default)
    {
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (character, _) = await LoadOwnedCharacterForWriteAsync(id, characterId, ct);
            var picture = character.PictureId is { } pictureId ? await LoadCharacterPictureAsync(pictureId, ct) : null;
            context.CampaignCharacters.Remove(character);
            if (picture is not null)
                context.StoredFiles.Remove(picture);
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            if (picture is not null)
                files.CleanUpBlob(picture.BlobKey, picture.Id);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task<(StoredFilePictureResponse Picture, bool Created)> SetCharacterPictureAsync(long id, long characterId,
        string fileName, string mediaType, Stream content, CancellationToken ct = default)
    {
        var staged = await files.StageAsync(StoredFileKind.Picture, StoredFileLimits.CatalogPictureBytes,
            fileName, mediaType, content, ct);
        IDbContextTransaction? transaction = null;
        var commitAttempted = false;
        try
        {
            transaction = await context.Database.BeginTransactionAsync(ct);
            var (character, userId) = await LoadOwnedCharacterForWriteAsync(id, characterId, ct);
            var previous = character.PictureId is { } previousId ? await LoadCharacterPictureAsync(previousId, ct) : null;
            var picture = staged.ToEntity(StoredFileKind.Picture, userId);
            context.StoredFiles.Add(picture);
            await context.SaveChangesAsync(ct);
            character.PictureId = picture.Id;
            if (previous is not null)
                context.StoredFiles.Remove(previous);
            await context.SaveChangesAsync(ct);
            commitAttempted = true;
            await transaction.CommitAsync(ct);
            if (previous is not null)
                files.CleanUpBlob(previous.BlobKey, previous.Id);
            return (new StoredFilePictureResponse { Id = picture.Id }, previous is null);
        }
        catch (Exception ex)
        {
            await StoredFileWriteHelper.CleanUpFailedWriteAsync(files, logger, staged.BlobKey,
                transaction, commitAttempted, ex);
            if (ex.IsPostgresDeadlock() || StoredFileWriteHelper.IsSerializationFailure(ex))
                throw new ConflictException(StringConstants.CampaignChangedConcurrently);
            throw;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
    }

    /// <inheritdoc />
    public async Task RemoveCharacterPictureAsync(long id, long characterId, CancellationToken ct = default)
    {
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (character, _) = await LoadOwnedCharacterForWriteAsync(id, characterId, ct);
            var pictureId = character.PictureId ?? throw new NotFoundException(StringConstants.StoredFileNotFound);
            var picture = await LoadCharacterPictureAsync(pictureId, ct);
            character.PictureId = null;
            context.StoredFiles.Remove(picture);
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            files.CleanUpBlob(picture.BlobKey, picture.Id);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    private IQueryable<CampaignCharacter> CharactersInCampaign(long id) => context.CampaignCharacters
        .Where(character => character.Participant.CampaignId == id);

    private async Task<(Campaign Campaign, User Actor, CampaignParticipant Participant)> LoadCharacterOwnerAsync(
        long id, CancellationToken ct)
    {
        var actorId = authContext.GetUserIdOrThrow();
        var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
        if (campaign.MasterAssignments.Single().UserId == actorId)
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        RequireNotEndedCampaign(campaign);
        return (campaign, actor, GetParticipant(campaign, actorId));
    }

    private async Task<(CampaignCharacter Character, long UserId)> LoadOwnedCharacterForWriteAsync(long id,
        long characterId, CancellationToken ct)
    {
        var (campaign, actor, participant) = await LoadCharacterOwnerAsync(id, ct);
        var character = await CharactersInCampaign(id).SingleOrDefaultAsync(item => item.Id == characterId, ct)
            ?? throw new NotFoundException(StringConstants.CampaignCharacterNotFound);
        if (character.CampaignParticipantId != participant.Id)
            throw new AuthorizationException(StringConstants.InsufficientPermissions);

        await CoordinateAccountsAsync([], actor, ct);
        await AdvanceCampaignVersionsAsync([campaign], ct);
        return (character, actor.Id);
    }

    private Task<StoredFile> LoadCharacterPictureAsync(long id, CancellationToken ct) =>
        context.StoredFiles.SingleAsync(file => file.Id == id && file.Kind == StoredFileKind.Picture, ct);

    /// <inheritdoc />
    public async Task<long> RecordSessionAsync(long id, DateOnly occurrenceDate, IDbContextTransaction transaction,
        CancellationToken ct)
    {
        RequireCurrentTransaction(transaction);
        try
        {
            var campaign = await context.Campaigns.SingleOrDefaultAsync(item => item.Id == id, ct)
                ?? throw new NotFoundException(StringConstants.CampaignNotFound);
            if (campaign.IsOneshot)
                throw new ConflictException(StringConstants.CampaignSessionRecordingRequiresRecurring);

            RequireSessionDateOnOrAfterCreation(occurrenceDate, await GetCampaignCreationDateAsync(id, ct));
            if (await SessionsForCampaign(id).AnyAsync(item => item.Date == occurrenceDate || item.ScheduledOn == occurrenceDate, ct)
                || await context.CampaignSkippedOccurrences.AnyAsync(item => item.CampaignId == id
                    && item.ScheduledOn == occurrenceDate, ct))
                throw new ConflictException(StringConstants.CampaignSessionDateOccupied);

            var sessions = await RecordSessionsAsync(campaign, [occurrenceDate], transaction, ct);
            return sessions[0].Id;
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task<CampaignSessionResponse> AssignSessionDateAsync(long id, long sessionId,
        AssignCampaignSessionDateRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var date = request.Date!.Value;
        var actorId = authContext.GetUserIdOrThrow();
        var today = InstanceCalendarHelper.GetDate(timeProvider.GetUtcNow(), instanceZone);
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            var sessions = SessionsForCampaign(id).Where(session => session.Id == sessionId);
            var session = await sessions.SingleOrDefaultAsync(ct)
                ?? throw new NotFoundException(StringConstants.CampaignSessionNotFound);

            if (session.Date != date)
            {
                var isMove = session.Date is not null;
                if (isMove)
                {
                    RequireNotEndedCampaign(campaign);
                    if (session.Date < today || date < today)
                        throw new BusinessValidationException(StringConstants.CampaignSessionMoveRequiresCurrentOrFuture);
                }
                else
                {
                    RequireCampaignManager(campaign, actorId);
                    if (!campaign.IsOneshot)
                        throw new ConflictException(StringConstants.CampaignSessionDateRequiresOneshot);
                    if (campaign.Status != CampaignStatus.Ongoing)
                        throw new ConflictException(StringConstants.CampaignSessionDateRequiresOngoing);
                }

                RequireSessionDateOnOrAfterCreation(date, await GetCampaignCreationDateAsync(id, ct));
                if (await SessionsForCampaign(id).AnyAsync(item => item.Id != sessionId && item.Date == date, ct))
                    throw new ConflictException(StringConstants.CampaignSessionDateOccupied);

                var recipients = await CoordinateGroupWriteAsync(campaign, actor, ct);
                session.Date = date;
                session.IsDateCorrected = isMove;
                await context.SaveChangesAsync(ct);
                await NotifyAsync(transaction, recipients, NotificationKind.SessionDateChanged,
                    StringConstants.CampaignSessionDateChangedTitle, StringConstants.CampaignSessionDateChangedDescription,
                    new NotificationContext { ActorUserId = actorId, CampaignId = id, SessionId = sessionId }, ct);
            }

            var result = await sessions.AsNoTracking().AsSingleQuery().Select(SessionProjection(today)).SingleOrDefaultAsync(ct)
                ?? throw new NotFoundException(StringConstants.CampaignSessionNotFound);
            await transaction.CommitAsync(ct);
            return result.ToResponse();
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task<CampaignResponse> UpdateScheduleAsync(long id, UpdateCampaignScheduleRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var weekdays = NormalizeWeekdays(request.Weekdays);
        var actorId = authContext.GetUserIdOrThrow();
        var today = InstanceCalendarHelper.GetDate(timeProvider.GetUtcNow(), instanceZone);
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            var master = RequireCampaignManager(campaign, actorId);
            RequireNotEndedCampaign(campaign);
            if (campaign.IsOneshot)
                throw new ConflictException(StringConstants.CampaignScheduleRequiresRecurring);

            var current = await LatestScheduleAsync(id, ct);
            var start = request.TrackingStartDate ?? campaign.TrackingStartDate ?? today;
            RequireTrackingStartOnOrAfterCreation(start, await GetCampaignCreationDateAsync(id, ct));
            if (campaign.TrackingStartDate < start
                && await SessionsForCampaign(id).AnyAsync(session => session.Date < start, ct))
                throw new ConflictException(StringConstants.CampaignScheduleStartSkipsSession);

            var weekdaysChanged = current is null || !weekdays.SequenceEqual(current.Weekdays);
            var userIds = campaign.Participants.OrderBy(participant => participant.Id)
                .Select(participant => participant.UserId).ToArray();
            if (!weekdaysChanged && start == campaign.TrackingStartDate)
                return campaign.ToResponse(master.UserId, userIds, weekdays);

            DateOnly[] reserve = [];
            (CampaignSession Session, DateOnly Date)[] moves = [];
            if (current is null && campaign.Status == CampaignStatus.Ongoing)
                reserve = await PlanInitialReserveAsync(id, start, today, weekdays, ct);
            else if (current is not null && weekdaysChanged)
            {
                moves = await PlanScheduleMovesAsync(id, start, today, weekdays, ct);
            }

            var recipients = current is not null && weekdaysChanged ? userIds.Where(userId => userId != actorId).ToArray() : [];
            await CoordinateAccountsAsync(recipients, actor, ct);
            await AdvanceCampaignVersionsAsync([campaign], ct);
            campaign.TrackingStartDate = start;
            if (weekdaysChanged)
                AddScheduleRevision(campaign, today, (current?.Revision ?? 0) + 1, weekdays);

            foreach (var (session, date) in moves)
            {
                session.Date = date;
                session.ScheduledOn = date;
            }

            await context.SaveChangesAsync(ct);
            if (reserve.Length != 0)
                await RecordSessionsAsync(campaign, reserve, transaction, ct);

            await NotifyAsync(transaction, recipients, NotificationKind.CampaignDaysChanged,
                StringConstants.CampaignDaysChangedTitle, StringConstants.CampaignDaysChangedDescription,
                new NotificationContext { ActorUserId = actorId, CampaignId = id }, ct);
            await transaction.CommitAsync(ct);
            return campaign.ToResponse(master.UserId, userIds, weekdays);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task<CampaignResponse> ConvertToRecurringAsync(long id, ConvertCampaignToRecurringRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var weekdays = NormalizeWeekdays(request.Weekdays);
        var actorId = authContext.GetUserIdOrThrow();
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            var master = RequireCampaignManager(campaign, actorId);
            if (!campaign.IsOneshot)
                throw new ConflictException(StringConstants.CampaignAlreadyRecurring);

            var previousStatus = campaign.Status;
            var instant = timeProvider.GetUtcNow();
            var today = InstanceCalendarHelper.GetDate(instant, instanceZone);
            var undatedSession = await SessionsForCampaign(id).SingleOrDefaultAsync(session => session.Date == null, ct);
            var reserve = previousStatus == CampaignStatus.Paused
                ? [] : await PlanInitialReserveAsync(id, today, today, weekdays, ct);
            var userIds = campaign.Participants.OrderBy(participant => participant.Id)
                .Select(participant => participant.UserId).ToArray();
            var recipients = userIds.Where(userId => userId != actorId).ToArray();
            await CoordinateAccountsAsync(recipients, actor, ct);
            campaign.IsOneshot = false;
            campaign.TrackingStartDate = today;
            if (previousStatus == CampaignStatus.Ended)
                campaign.Status = CampaignStatus.Ongoing;
            await context.SaveChangesAsync(ct);

            if (undatedSession is not null)
                context.CampaignSessions.Remove(undatedSession);
            AddScheduleRevision(campaign, today, 1, weekdays);
            context.CampaignLifecycleChanges.Add(new CampaignLifecycleChange
            {
                CampaignId = id,
                ActorUserId = actorId,
                EffectiveOn = today,
                RecordedAt = instant.UtcDateTime,
                Kind = CampaignLifecycleChangeKind.ModeChanged,
                PreviousIsOneshot = true,
                NewIsOneshot = false,
            });
            if (previousStatus == CampaignStatus.Ended)
                AddStatusChange(campaign, previousStatus, actorId, today, instant.UtcDateTime);
            if (reserve.Length != 0)
                await RecordSessionsAsync(campaign, reserve, transaction, ct);
            else
                await context.SaveChangesAsync(ct);

            await NotifyAsync(transaction, recipients, NotificationKind.CampaignModeChanged,
                StringConstants.CampaignModeChangedTitle, StringConstants.CampaignModeChangedDescription,
                new NotificationContext { ActorUserId = actorId, CampaignId = id }, ct);
            await transaction.CommitAsync(ct);
            return campaign.ToResponse(master.UserId, userIds, weekdays);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task SetSessionAbsenceAsync(long id, long sessionId, long userId, bool isAbsent,
        CancellationToken ct = default)
    {
        RequestValidationHelper.ValidateId(userId);
        var actorId = authContext.GetUserIdOrThrow();
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            RequireNotEndedCampaign(campaign);
            var session = await LoadSessionAsync(id, sessionId, ct);
            if (session.Date is null)
                throw new ConflictException(StringConstants.CampaignSessionAbsenceRequiresDate);

            var participant = await context.CampaignParticipants.Where(item => item.CampaignId == id && item.UserId == userId)
                .Select(item => new
                {
                    item.Id,
                    IsCovered = item.Periods.Any(period => period.StartedOn <= session.Date
                        && (period.EndedOn == null || period.EndedOn >= session.Date)),
                }).SingleOrDefaultAsync(ct) ?? throw new NotFoundException(StringConstants.CampaignParticipantNotFound);
            var absence = await context.CampaignSessionAbsences.SingleOrDefaultAsync(item => item.SessionId == sessionId
                && item.ParticipantId == participant.Id, ct);
            if (isAbsent == (absence is not null))
                return;
            if (isAbsent && !participant.IsCovered)
                throw new ConflictException(StringConstants.CampaignSessionAbsenceRequiresParticipation);

            await CoordinateAccountsAsync([], actor, ct);
            await AdvanceCampaignVersionsAsync([campaign], ct);
            if (isAbsent)
                context.CampaignSessionAbsences.Add(new CampaignSessionAbsence { SessionId = sessionId, ParticipantId = participant.Id });
            else
                context.CampaignSessionAbsences.Remove(absence!);
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task<CampaignSessionResponse> SetSessionCancellationAsync(long id, long sessionId, bool isCancelled,
        CancellationToken ct = default)
    {
        var actorId = authContext.GetUserIdOrThrow();
        var today = InstanceCalendarHelper.GetDate(timeProvider.GetUtcNow(), instanceZone);
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            RequireNotEndedCampaign(campaign);
            var session = await LoadSessionAsync(id, sessionId, ct);
            if (campaign.IsOneshot || session.Date is null)
                throw new ConflictException(StringConstants.CampaignSessionCancellationRequiresDatedRecurring);

            var sessions = SessionsForCampaign(id).Where(item => item.Id == sessionId);
            if (isCancelled && await sessions.Select(SessionProjection(today))
                .AnyAsync(row => row.Status == CampaignSessionStatus.Cancelled, ct))
                throw new ConflictException(StringConstants.CampaignSessionAlreadyCancelled);
            if (!isCancelled && !session.IsNotHeld)
                throw new ConflictException(StringConstants.CampaignSessionNotExplicitlyCancelled);

            await CoordinateAccountsAsync([], actor, ct);
            await AdvanceCampaignVersionsAsync([campaign], ct);
            session.IsNotHeld = isCancelled;
            await context.SaveChangesAsync(ct);

            var result = await sessions.AsNoTracking().AsSingleQuery().Select(SessionProjection(today)).SingleOrDefaultAsync(ct)
                ?? throw new NotFoundException(StringConstants.CampaignSessionNotFound);
            await transaction.CommitAsync(ct);
            return result.ToResponse();
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task DeleteSessionAsync(long id, long sessionId, CancellationToken ct = default)
    {
        var actorId = authContext.GetUserIdOrThrow();
        var today = InstanceCalendarHelper.GetDate(timeProvider.GetUtcNow(), instanceZone);
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
            RequireCampaignManager(campaign, actorId);
            RequireNotEndedCampaign(campaign);
            var session = await LoadSessionAsync(id, sessionId, ct);
            if (campaign.IsOneshot || session.Date is not { } date || date >= today)
                throw new ConflictException(StringConstants.CampaignSessionDeleteRequiresPast);

            await CoordinateAccountsAsync([], actor, ct);
            await AdvanceCampaignVersionsAsync([campaign], ct);
            await SkipOccurrencesAsync(id, [session.ScheduledOn ?? date], ct);
            context.CampaignSessions.Remove(session);
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task GenerateSessionsAsync(CancellationToken ct)
    {
        var today = InstanceCalendarHelper.GetDate(timeProvider.GetUtcNow(), instanceZone);
        var eligible = context.Campaigns.Where(campaign => !campaign.IsOneshot && campaign.Status == CampaignStatus.Ongoing
            && campaign.TrackingStartDate != null);
        long lastId = 0;
        while (true)
        {
            var ids = await eligible.Where(campaign => campaign.Id > lastId).OrderBy(campaign => campaign.Id)
                .Select(campaign => campaign.Id).Take(GenerationPageSize).ToListAsync(ct);
            if (ids.Count == 0)
                return;

            foreach (var id in ids)
            {
                try
                {
                    await using var transaction = await context.Database.BeginTransactionAsync(ct);
                    var campaign = await eligible.SingleOrDefaultAsync(item => item.Id == id, ct);
                    if (campaign is null)
                        continue;

                    var start = campaign.TrackingStartDate!.Value;
                    var revisions = await context.CampaignScheduleRevisions.AsNoTracking().Where(item => item.CampaignId == id)
                        .OrderBy(item => item.EffectiveOn).ThenBy(item => item.Revision).ToListAsync(ct);
                    var latest = revisions[^1];
                    if (latest.EffectiveOn > today)
                        continue;

                    var (occupied, upcoming) = await ReadOccurrenceDatesAsync(id, today, ct);
                    var dates = start < today ? await MissingPastOccurrencesAsync(id, start, today, revisions, occupied, ct) : [];
                    if (upcoming < UpcomingSessionReserve)
                    {
                        dates.AddRange(FreeDates(start > today ? start : today, latest.Weekdays, occupied, ct)
                            .Take(UpcomingSessionReserve - upcoming));
                    }

                    if (dates.Count != 0)
                    {
                        await RecordSessionsAsync(campaign, dates, transaction, ct);
                        await transaction.CommitAsync(ct);
                    }
                }
                catch (Exception ex) when (ex is DbUpdateConcurrencyException || ex.IsPostgresDeadlock())
                {
                    logger.LogWarning(ex, "Session generation skipped campaign {CampaignId} after a write conflict", id);
                }
                finally
                {
                    context.ChangeTracker.Clear();
                }
            }

            lastId = ids[^1];
        }
    }

    private async Task<List<DateOnly>> MissingPastOccurrencesAsync(long id, DateOnly start, DateOnly today,
        List<CampaignScheduleRevision> revisions, HashSet<DateOnly> occupied, CancellationToken ct)
    {
        var changes = context.CampaignLifecycleChanges.Where(item => item.CampaignId == id && item.EffectiveOn < today
            && (item.Kind == CampaignLifecycleChangeKind.Paused || item.Kind == CampaignLifecycleChangeKind.Resumed
                || item.Kind == CampaignLifecycleChangeKind.Reactivated))
            .Select(item => new { Date = item.EffectiveOn, Delta = item.Kind == CampaignLifecycleChangeKind.Paused ? -1 : 1 });
        var completions = context.CampaignCompletions.Where(item => item.CampaignId == id && item.CompletedOn < today
            && item.PreviousStatus == CampaignStatus.Ongoing)
            .Select(item => new { Date = item.CompletedOn, Delta = -1 });
        var events = await changes.Concat(completions).OrderBy(item => item.Date).ToListAsync(ct);
        var days = revisions.Select(item => item.Weekdays.Select(Enum.Parse<DayOfWeek>).ToHashSet()).ToArray();
        var occurrences = new List<DateOnly>();
        var active = 1;
        var nextEvent = 0;
        var revisionIndex = 0;
        for (var day = start.DayNumber; day < today.DayNumber; day++)
        {
            ct.ThrowIfCancellationRequested();
            var date = DateOnly.FromDayNumber(day);
            while (nextEvent < events.Count && events[nextEvent].Date < date)
                active += events[nextEvent++].Delta;
            while (revisionIndex + 1 < revisions.Count && revisions[revisionIndex + 1].EffectiveOn <= date)
                revisionIndex++;

            if (!days[revisionIndex].Contains(date.DayOfWeek) || occupied.Contains(date))
                continue;
            if (active > 0 || events.Skip(nextEvent).TakeWhile(item => item.Date == date).Any(item => item.Delta > 0))
                occurrences.Add(date);
        }

        return occurrences;
    }

    /// <inheritdoc />
    public async Task<PagedResponse<CampaignSessionResponse>> QuerySessionsAsync(long id, CampaignSessionQueryRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var today = InstanceCalendarHelper.GetDate(timeProvider.GetUtcNow(), instanceZone);
        var sessions = SessionsForCampaign(id).AsNoTracking().AsSingleQuery().Select(SessionProjection(today));
        if (request.Status is { } status)
            sessions = sessions.Where(row => row.Status == status);

        var page = await sessions.ToPagedResponseAsync(new PagedRequest { Page = request.Page, PageSize = request.PageSize },
            query => query.OrderBy(row => row.Session.Date == null).ThenByDescending(row => row.Session.Date)
                .ThenBy(row => row.Session.Id), row => row, row => row.ToResponse(), ct);
        if (page.TotalCount == 0 && !await context.Campaigns.AnyAsync(campaign => campaign.Id == id, ct))
            throw new NotFoundException(StringConstants.CampaignNotFound);

        return page;
    }

    /// <inheritdoc />
    public async Task<UserProfileStatisticsResponse> GetUserPlayStatisticsAsync(long userId, CancellationToken ct = default)
    {
        var today = InstanceCalendarHelper.GetDate(timeProvider.GetUtcNow(), instanceZone);
        var campaignIds = context.CampaignParticipants.Where(participant => participant.UserId == userId)
            .Select(participant => participant.CampaignId);
        var statistics = await context.CampaignSessions.AsNoTracking()
            .Where(session => campaignIds.Contains(session.CampaignId))
            .Select(SessionProjection(today))
            .Where(row => row.Status == CampaignSessionStatus.Held && row.CoveredUserIds.Contains(userId))
            .GroupBy(_ => 1)
            .Select(group => new UserProfileStatisticsResponse
            {
                MasterSessionCount = group.LongCount(row => row.MasterUserId == userId),
                PlayerSessionCount = group.LongCount(row => row.MasterUserId != userId),
                GameCount = group.Select(row => row.Session.Campaign.GameId).Distinct().LongCount(),
                CampaignCount = group.Select(row => row.Session.CampaignId).Distinct().LongCount(),
            }).SingleOrDefaultAsync(ct);
        return statistics ?? new UserProfileStatisticsResponse();
    }

    private Expression<Func<CampaignSession, CampaignSessionRow>> SessionProjection(DateOnly today) => session =>
        new CampaignSessionRow
        {
            Session = session,
            CoveredUserIds = context.CampaignParticipants.Where(participant => participant.CampaignId == session.CampaignId
                && participant.Periods.Any(period => period.StartedOn <= session.Date
                    && (period.EndedOn == null || period.EndedOn >= session.Date))
                && !session.Absences.Any(absence => absence.ParticipantId == participant.Id))
                .OrderBy(participant => participant.UserId).Select(participant => participant.UserId).ToArray(),
            AbsentUserIds = session.Absences.OrderBy(absence => absence.Participant.UserId)
                .Select(absence => absence.Participant.UserId).ToArray(),
            MasterUserId = context.CampaignMasterAssignments
                .Where(assignment => assignment.CampaignId == session.CampaignId
                    && assignment.StartedOn <= session.Date
                    && (assignment.EndedOn == null || assignment.EndedOn >= session.Date)
                    && !context.CampaignMasterAssignments.Any(next => next.CampaignId == session.CampaignId
                        && next.PreviousAssignmentId == assignment.Id && next.StartedOn <= session.Date))
                .Select(assignment => (long?)assignment.UserId).SingleOrDefault(),
            Status = session.IsNotHeld
                ? CampaignSessionStatus.Cancelled
                : session.Date == null || session.Date >= today
                    ? CampaignSessionStatus.Planned
                    : (context.CampaignLifecycleChanges.Any(change => change.CampaignId == session.CampaignId
                        && change.EffectiveOn == session.Date
                        && (change.Kind == CampaignLifecycleChangeKind.Resumed
                            || change.Kind == CampaignLifecycleChangeKind.Reactivated))
                        || 1 + context.CampaignLifecycleChanges.Count(change => change.CampaignId == session.CampaignId
                            && change.EffectiveOn < session.Date && (change.Kind == CampaignLifecycleChangeKind.Resumed
                                || change.Kind == CampaignLifecycleChangeKind.Reactivated))
                        > context.CampaignLifecycleChanges.Count(change => change.CampaignId == session.CampaignId
                            && change.EffectiveOn < session.Date && change.Kind == CampaignLifecycleChangeKind.Paused)
                        + context.CampaignCompletions.Count(completion => completion.CampaignId == session.CampaignId
                            && completion.CompletedOn < session.Date && completion.PreviousStatus == CampaignStatus.Ongoing))
                        ? CampaignSessionStatus.Held
                        : CampaignSessionStatus.Cancelled,
        };

    private IQueryable<CampaignSession> SessionsForCampaign(long id) => context.CampaignSessions
        .Where(session => session.CampaignId == id);

    private async Task<CampaignSession> LoadSessionAsync(long id, long sessionId, CancellationToken ct) =>
        await SessionsForCampaign(id).SingleOrDefaultAsync(session => session.Id == sessionId, ct)
            ?? throw new NotFoundException(StringConstants.CampaignSessionNotFound);

    private Task<CampaignScheduleRevision?> LatestScheduleAsync(long id, CancellationToken ct) =>
        context.CampaignScheduleRevisions.AsNoTracking().Where(revision => revision.CampaignId == id)
            .OrderByDescending(revision => revision.Revision).FirstOrDefaultAsync(ct);

    private void AddScheduleRevision(Campaign campaign, DateOnly date, int number, string[] weekdays) =>
        context.CampaignScheduleRevisions.Add(new CampaignScheduleRevision
        {
            Campaign = campaign,
            EffectiveOn = date,
            Revision = number,
            Weekdays = weekdays,
        });

    private static string[] NormalizeWeekdays(string[] weekdays) => weekdays.OrderBy(Enum.Parse<DayOfWeek>).ToArray();

    private async Task<DateOnly[]> PlanInitialReserveAsync(long id, DateOnly start, DateOnly today, string[] weekdays,
        CancellationToken ct)
    {
        var (dates, upcoming) = await ReadOccurrenceDatesAsync(id, today, ct);
        return RequiredScheduleDates(start, today, weekdays, dates, ct, Math.Max(0, UpcomingSessionReserve - upcoming));
    }

    private static void RequireTrackingStartOnOrAfterCreation(DateOnly? start, DateOnly createdOn)
    {
        if (start < createdOn)
            throw new BusinessValidationException(StringConstants.CampaignScheduleStartBeforeCreation);
    }

    private async Task<(CampaignSession Session, DateOnly Date)[]> PlanScheduleMovesAsync(long id, DateOnly start,
        DateOnly today, string[] weekdays, CancellationToken ct)
    {
        var selected = weekdays.Select(Enum.Parse<DayOfWeek>).ToHashSet();
        var candidates = await SessionsForCampaign(id).Where(session => session.Date >= today && session.ScheduledOn != null
            && !session.IsDateCorrected && !session.IsNotHeld).OrderBy(session => session.Date).ThenBy(session => session.Id)
            .ToListAsync(ct);
        var moves = candidates.Where(session => !selected.Contains(session.Date!.Value.DayOfWeek)).ToArray();
        if (moves.Length == 0)
            return [];

        var (occupied, _) = await ReadOccurrenceDatesAsync(id, today, ct);
        var dates = RequiredScheduleDates(start, today, weekdays, occupied, ct, moves.Length);
        return moves.Zip(dates).ToArray();
    }

    private async Task<(HashSet<DateOnly> Dates, int Upcoming)> ReadOccurrenceDatesAsync(long id, DateOnly today,
        CancellationToken ct)
    {
        var dates = (await context.CampaignSkippedOccurrences.Where(occurrence => occurrence.CampaignId == id)
            .Select(occurrence => occurrence.ScheduledOn).ToListAsync(ct)).ToHashSet();
        var sessions = await SessionsForCampaign(id).Select(session => new { session.Date, session.ScheduledOn, session.IsNotHeld })
            .ToListAsync(ct);
        var upcoming = 0;
        foreach (var session in sessions)
        {
            if (session.ScheduledOn is { } scheduledOn)
                dates.Add(scheduledOn);
            if (session.Date is not { } date)
                continue;
            dates.Add(date);
            if (date >= today && !session.IsNotHeld)
                upcoming++;
        }

        return (dates, upcoming);
    }

    private static DateOnly[] RequiredScheduleDates(DateOnly start, DateOnly today, string[] weekdays, HashSet<DateOnly> occupied,
        CancellationToken ct, int count = UpcomingSessionReserve)
    {
        var dates = FreeDates(start > today ? start : today, weekdays, occupied, ct).Take(count).ToArray();
        if (dates.Length != count)
            throw new BusinessValidationException(StringConstants.CampaignScheduleCalendarLimit);
        return dates;
    }

    private static IEnumerable<DateOnly> FreeDates(DateOnly start, string[] weekdays, HashSet<DateOnly> occupied,
        CancellationToken ct)
    {
        var selected = weekdays.Select(Enum.Parse<DayOfWeek>).ToHashSet();
        for (var day = start.DayNumber; day <= DateOnly.MaxValue.DayNumber; day++)
        {
            ct.ThrowIfCancellationRequested();
            var date = DateOnly.FromDayNumber(day);
            if (selected.Contains(date.DayOfWeek) && !occupied.Contains(date))
                yield return date;
        }
    }

    private async Task SkipOccurrencesAsync(long id, DateOnly[] dates, CancellationToken ct)
    {
        if (dates.Length == 0)
            return;

        var existing = await context.CampaignSkippedOccurrences.Where(item => item.CampaignId == id
            && dates.Contains(item.ScheduledOn)).Select(item => item.ScheduledOn).ToListAsync(ct);
        context.CampaignSkippedOccurrences.AddRange(dates.Except(existing)
            .Select(date => new CampaignSkippedOccurrence { CampaignId = id, ScheduledOn = date }));
    }

    private async Task<CampaignSession[]> RecordSessionsAsync(Campaign campaign, IReadOnlyCollection<DateOnly> dates,
        IDbContextTransaction transaction, CancellationToken ct)
    {
        RequireCurrentTransaction(transaction);
        await AdvanceCampaignVersionsAsync([campaign], ct);
        var sessions = dates.Select(date => AddSession(campaign, date, date)).ToArray();
        await context.SaveChangesAsync(ct);
        return sessions;
    }

    private CampaignSession AddSession(Campaign campaign, DateOnly? date, DateOnly? scheduledOn = null)
    {
        var session = new CampaignSession { Campaign = campaign, Date = date, ScheduledOn = scheduledOn };
        context.CampaignSessions.Add(session);
        return session;
    }

    private Task<DateOnly> GetCampaignCreationDateAsync(long id, CancellationToken ct) => context.CampaignLifecycleChanges
        .Where(change => change.CampaignId == id && change.Kind == CampaignLifecycleChangeKind.Created)
        .Select(change => change.EffectiveOn).SingleAsync(ct);

    private static void RequireSessionDateOnOrAfterCreation(DateOnly? date, DateOnly createdOn)
    {
        if (date < createdOn)
            throw new BusinessValidationException(StringConstants.CampaignSessionDateBeforeCreation);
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
        if (request.MemberUserId is not null)
            query = query.Where(campaign => campaign.Participants.Any(participant =>
                participant.UserId == request.MemberUserId && participant.Periods.Any(period => period.EndedAt == null)));

        return await query.ToPagedResponseAsync(request, SortMap, campaign => new CampaignCurrentRow
        {
            Campaign = campaign,
            MasterUserId = campaign.MasterAssignments.Where(assignment => assignment.EndedAt == null)
                .Select(assignment => (long?)assignment.UserId).SingleOrDefault(),
            UserIds = campaign.Participants.Where(participant => participant.Periods.Any(period => period.EndedAt == null))
                .OrderBy(participant => participant.Id).Select(participant => participant.UserId).ToList(),
            Weekdays = campaign.ScheduleRevisions.OrderByDescending(revision => revision.Revision)
                .Select(revision => revision.Weekdays).FirstOrDefault(),
        }, result => result.Campaign.ToResponse(result.MasterUserId, result.UserIds, result.Weekdays), ct);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<CampaignHistoryItem>?> GetHistoryAsync(long id, CampaignHistoryQueryRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var page = new PagedRequest { Page = request.Page, PageSize = request.PageSize };
        var result = await HistoryForCampaign(id)
            .ToPagedResponseAsync(page, query => query.OrderByDescending(item => item.EffectiveOn)
                .ThenByDescending(item => item.RecordedAt).ThenBy(item => item.Source).ThenBy(item => item.SourceId)
                .ThenBy(item => item.IsEnd), item => item, item => item.ToResponse(), ct);
        return result.TotalCount > 0 || await context.Campaigns.AnyAsync(campaign => campaign.Id == id, ct)
            ? result
            : null;
    }

    private IQueryable<CampaignHistoryRow> HistoryForCampaign(long campaignId)
    {
        var periods = context.CampaignParticipants.AsNoTracking().Where(participant => participant.CampaignId == campaignId)
            .SelectMany(participant => participant.Periods, (participant, period) => new { participant.UserId, Period = period });
        var masters = context.CampaignMasterAssignments.AsNoTracking().Where(item => item.CampaignId == campaignId);

        var lifecycle = context.CampaignLifecycleChanges.AsNoTracking().Where(change => change.CampaignId == campaignId)
            .Select(change => new CampaignHistoryRow
            {
                Source = Source.Lifecycle,
                SourceId = change.Id,
                IsEnd = false,
                EffectiveOn = change.EffectiveOn,
                RecordedAt = change.RecordedAt,
                ActorUserId = change.ActorUserId,
                Fact = Fact.Lifecycle,
                Cause = null,
                UserId = null,
                PreviousMasterUserId = null,
                PreviousStatus = null,
                LifecycleKind = change.Kind.ToString(),
                PreviousIsOneshot = change.PreviousIsOneshot,
                NewIsOneshot = change.NewIsOneshot,
            });
        var participationStarts = periods.Select(item => new CampaignHistoryRow
        {
            Source = Source.Participation,
            SourceId = item.Period.Id,
            IsEnd = false,
            EffectiveOn = item.Period.StartedOn,
            RecordedAt = item.Period.StartedAt,
            ActorUserId = item.Period.StartedByUserId,
            Fact = Fact.CampaignParticipationStarted,
            Cause = item.Period.StartCause.ToString(),
            UserId = item.UserId,
            PreviousMasterUserId = null,
            PreviousStatus = null,
            LifecycleKind = null,
            PreviousIsOneshot = null,
            NewIsOneshot = null,
        });
        var participationEnds = periods.Where(item => item.Period.EndedAt != null)
            .Select(item => new CampaignHistoryRow
            {
                Source = Source.Participation,
                SourceId = item.Period.Id,
                IsEnd = true,
                EffectiveOn = item.Period.EndedOn!.Value,
                RecordedAt = item.Period.EndedAt!.Value,
                ActorUserId = item.Period.EndedByUserId!.Value,
                Fact = Fact.CampaignParticipationEnded,
                Cause = item.Period.EndCause!.Value.ToString(),
                UserId = item.UserId,
                PreviousMasterUserId = null,
                PreviousStatus = null,
                LifecycleKind = null,
                PreviousIsOneshot = null,
                NewIsOneshot = null,
            });
        var masterStarts = masters.Select(item => new CampaignHistoryRow
        {
            Source = Source.Master,
            SourceId = item.Id,
            IsEnd = false,
            EffectiveOn = item.StartedOn,
            RecordedAt = item.StartedAt,
            ActorUserId = item.StartedByUserId,
            Fact = item.PreviousAssignmentId == null ? Fact.CampaignMasterAssigned : Fact.CampaignMasterChanged,
            Cause = item.StartCause.ToString(),
            UserId = item.UserId,
            PreviousMasterUserId = item.PreviousAssignment!.UserId,
            PreviousStatus = null,
            LifecycleKind = null,
            PreviousIsOneshot = null,
            NewIsOneshot = null,
        });
        var masterEnds = masters.Where(item => item.EndedAt != null && !masters.Any(next => next.PreviousAssignmentId == item.Id))
            .Select(item => new CampaignHistoryRow
            {
                Source = Source.Master,
                SourceId = item.Id,
                IsEnd = true,
                EffectiveOn = item.EndedOn!.Value,
                RecordedAt = item.EndedAt!.Value,
                ActorUserId = item.EndedByUserId!.Value,
                Fact = Fact.CampaignMasterAssignmentEnded,
                Cause = null,
                UserId = item.UserId,
                PreviousMasterUserId = null,
                PreviousStatus = null,
                LifecycleKind = null,
                PreviousIsOneshot = null,
                NewIsOneshot = null,
            });
        var completions = context.CampaignCompletions.AsNoTracking().Where(item => item.CampaignId == campaignId)
            .Select(item => new CampaignHistoryRow
            {
                Source = Source.Completion,
                SourceId = item.Id,
                IsEnd = false,
                EffectiveOn = item.CompletedOn,
                RecordedAt = item.RecordedAt,
                ActorUserId = item.ActorUserId,
                Fact = Fact.CampaignCompleted,
                Cause = item.Cause.ToString(),
                UserId = null,
                PreviousMasterUserId = null,
                PreviousStatus = item.PreviousStatus.ToString(),
                LifecycleKind = null,
                PreviousIsOneshot = null,
                NewIsOneshot = null,
            });

        return lifecycle.Concat(participationStarts).Concat(participationEnds).Concat(masterStarts).Concat(masterEnds)
            .Concat(completions);
    }
}
