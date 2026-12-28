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

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var instant = timeProvider.GetUtcNow();
            var date = InstanceCalendarHelper.GetDate(instant, instanceZone);
            RequireSessionDateOnOrAfterCreation(request.OneshotSessionDate, date);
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
            if (campaign.IsOneshot)
                AddSession(campaign.Id, request.OneshotSessionDate);
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return campaign.ToResponse(creatorId, [creatorId]);
        }

        throw new ConflictException(StringConstants.AccountChangedConcurrently);
    }

    /// <inheritdoc />
    public async Task LeaveAsync(Guid id, CancellationToken ct = default)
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
    public async Task RemoveParticipantAsync(Guid id, string userId, CancellationToken ct = default)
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
    public async Task TransferMasterAsync(Guid id, TransferCampaignMasterRequest request, CancellationToken ct = default)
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
    public async Task<CampaignResponse> UpdateStatusAsync(Guid id, UpdateCampaignStatusRequest request,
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
                AddCompletion(id, actorId, date, instant.UtcDateTime, previousStatus, CampaignHistoryCause.ManualCompletion);
                await NotifyAsync(transaction, recipients, NotificationKind.CampaignCompleted,
                    StringConstants.CampaignCompletedTitle, StringConstants.CampaignCompletedDescription,
                    new NotificationContext { ActorUserId = actorId, CampaignId = id }, ct);
            }
            else
            {
                context.CampaignLifecycleChanges.Add(new CampaignLifecycleChange
                {
                    Id = Guid.NewGuid(),
                    CampaignId = id,
                    ActorUserId = actorId,
                    EffectiveOn = date,
                    RecordedAt = instant.UtcDateTime,
                    Kind = status switch
                    {
                        CampaignStatus.Paused => CampaignLifecycleChangeKind.Paused,
                        _ when previousStatus == CampaignStatus.Paused => CampaignLifecycleChangeKind.Resumed,
                        _ => CampaignLifecycleChangeKind.Reactivated,
                    },
                });
            }

            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return campaign.ToResponse(master.UserId, userIds);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    private Task<User> LoadActorAsync(string actorId, DateTime now, CancellationToken ct)
    {
        var stamp = authContext.SecurityStamp ?? throw new AuthenticationException(StringConstants.AuthenticationRequired);
        return UserEligibilityHelper.LoadAsync(context, actorId, stamp, now, ct);
    }

    private async Task<(Campaign Campaign, User Actor)> LoadGroupAsync(Guid id, string actorId, CancellationToken ct)
    {
        var actor = await LoadActorAsync(actorId, timeProvider.GetUtcNow().UtcDateTime, ct);
        var campaign = await WithActiveMembership()
            .SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new NotFoundException(StringConstants.CampaignNotFound);
        if (!campaign.Participants.Any(participant => participant.UserId == actorId))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        return (campaign, actor);
    }

    private static CampaignMasterAssignment RequireCampaignManager(Campaign campaign, string actorId)
    {
        var master = campaign.MasterAssignments.Single();
        if (actorId != campaign.CreatorUserId && actorId != master.UserId)
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        return master;
    }

    private static CampaignParticipant GetParticipant(Campaign campaign, string userId) =>
        campaign.Participants.SingleOrDefault(participant => participant.UserId == userId)
            ?? throw new NotFoundException(StringConstants.CampaignParticipantNotFound);

    private async Task<string[]> CoordinateGroupWriteAsync(Campaign campaign, User actor, CancellationToken ct)
    {
        var recipients = campaign.Participants.Select(participant => participant.UserId)
            .Where(userId => userId != actor.Id).ToArray();
        await CoordinateAccountsAsync(recipients, actor, ct);
        await AdvanceCampaignVersionsAsync([campaign], ct);
        return recipients;
    }

    private async Task EndParticipationAsync(CampaignParticipant participant, string actorId, CampaignHistoryCause cause,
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
    public async Task SendInvitationAsync(Guid id, SendCampaignInvitationRequest request, CancellationToken ct = default)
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
                Id = Guid.NewGuid(),
                CampaignId = id,
                SenderUserId = actorId,
                RecipientUserId = target.Id,
                CreatedAt = now,
            };
            context.CampaignInvitations.Add(invitation);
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
    public async Task RespondToInvitationAsync(Guid id, RespondToCampaignInvitationRequest request,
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
    public async Task JoinAsync(Guid id, string userId, DateTimeOffset acceptedAt, IDbContextTransaction transaction,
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
                participant = new CampaignParticipant { Id = Guid.NewGuid(), CampaignId = id, UserId = userId };
                context.CampaignParticipants.Add(participant);
            }

            context.CampaignParticipationPeriods.Add(new CampaignParticipationPeriod
            {
                Id = Guid.NewGuid(),
                ParticipantId = participant.Id,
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
    public async Task EndParticipationForDeletedUserAsync(string userId, string actorId, DateTimeOffset deletedAt,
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
                AddMasterAssignment(master, successor, actorId, date, now, CampaignHistoryCause.AccountDeletionSuccession);
            }
            else if (campaign.Status != CampaignStatus.Ended)
            {
                AddCompletion(campaign.Id, actorId, date, now, campaign.Status,
                    CampaignHistoryCause.LastParticipantAccountDeletion);
                campaign.Status = CampaignStatus.Ended;
            }
        }

        await context.SaveChangesAsync(ct);
        foreach (var (_, master, successor, recipients) in changes)
            if (successor is not null)
                await NotifyMasterChangeAsync(transaction, recipients, master, successor, actorId, ct);
    }

    private static string? SelectSuccessor(string creatorId, CampaignParticipant[] remaining)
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

    private async Task CoordinateAccountsAsync(IEnumerable<string> recipients, User? actor, CancellationToken ct)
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

    private void AddCompletion(Guid campaignId, string actorId, DateOnly date, DateTime now,
        CampaignStatus previousStatus, CampaignHistoryCause cause) =>
        context.CampaignCompletions.Add(new CampaignCompletion
        {
            Id = Guid.NewGuid(),
            CampaignId = campaignId,
            ActorUserId = actorId,
            CompletedOn = date,
            RecordedAt = now,
            PreviousStatus = previousStatus,
            Cause = cause,
        });

    private static void EndPeriod(CampaignParticipationPeriod period, string actorId, DateOnly date, DateTime now,
        CampaignHistoryCause cause)
    {
        period.EndedOn = date;
        period.EndedAt = now;
        period.EndedByUserId = actorId;
        period.EndCause = cause;
    }

    private async Task EndCharacterActivityAsync(Guid[] participantIds, DateOnly date, DateTime now, CancellationToken ct)
    {
        var periods = await context.CampaignCharacterActivityPeriods
            .Where(period => period.EndedAt == null && participantIds.Contains(period.Character.CampaignParticipantId))
            .ToListAsync(ct);
        foreach (var period in periods)
            EndCharacterActivity(period, date, now);
    }

    private void StartCharacterActivity(Guid characterId, DateTimeOffset instant) =>
        context.CampaignCharacterActivityPeriods.Add(new CampaignCharacterActivityPeriod
        {
            Id = Guid.NewGuid(),
            CharacterId = characterId,
            StartedOn = InstanceCalendarHelper.GetDate(instant, instanceZone),
            StartedAt = instant.UtcDateTime,
        });

    private static void EndCharacterActivity(CampaignCharacterActivityPeriod period, DateOnly date, DateTime now)
    {
        period.EndedOn = date;
        period.EndedAt = now;
    }

    private static void EndAssignment(CampaignMasterAssignment assignment, string actorId, DateOnly date, DateTime now)
    {
        assignment.EndedOn = date;
        assignment.EndedAt = now;
        assignment.EndedByUserId = actorId;
    }

    private void AddMasterAssignment(CampaignMasterAssignment previous, string userId, string actorId, DateOnly date,
        DateTime now, CampaignHistoryCause cause)
    {
        context.CampaignMasterAssignments.Add(new CampaignMasterAssignment
        {
            Id = Guid.NewGuid(),
            CampaignId = previous.CampaignId,
            UserId = userId,
            StartedOn = date,
            StartedAt = now,
            StartedByUserId = actorId,
            StartCause = cause,
            PreviousAssignmentId = previous.Id,
        });
    }

    private Task NotifyMasterChangeAsync(IDbContextTransaction transaction, string[] recipients,
        CampaignMasterAssignment previous, string successorId, string actorId, CancellationToken ct) =>
        NotifyAsync(transaction, recipients, NotificationKind.CampaignMasterChanged,
            StringConstants.CampaignMasterChangedTitle, StringConstants.CampaignMasterChangedDescription,
            new NotificationContext
            {
                ActorUserId = actorId,
                CampaignId = previous.CampaignId,
                PreviousMasterUserId = previous.UserId,
                NewMasterUserId = successorId,
            }, ct);

    private async Task NotifyAsync(IDbContextTransaction transaction, string[] recipients, NotificationKind kind,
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
    public async Task<PagedResponse<CampaignCharacterResponse>> QueryCharactersAsync(Guid id,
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
    public async Task<CampaignCharacterResponse> GetCharacterAsync(Guid id, Guid characterId, CancellationToken ct = default)
    {
        var row = await CharactersInCampaign(id).AsNoTracking().Where(character => character.Id == characterId)
            .Select(CharacterProjection).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException(StringConstants.CampaignCharacterNotFound);
        return row.Character.ToResponse(row.UserId, row.IsActive);
    }

    /// <inheritdoc />
    public async Task<CampaignCharacterResponse> CreateCharacterAsync(Guid id, CreateCampaignCharacterRequest request,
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
                Id = Guid.NewGuid(),
                CampaignParticipantId = participant.Id,
                Name = request.Name,
            };
            context.CampaignCharacters.Add(character);
            if (request.IsActive)
                StartCharacterActivity(character.Id, timeProvider.GetUtcNow());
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
    public async Task<CampaignCharacterResponse> UpdateCharacterAsync(Guid id, Guid characterId,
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
                    StartCharacterActivity(characterId, instant);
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
    public async Task DeleteCharacterAsync(Guid id, Guid characterId, CancellationToken ct = default)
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
    public async Task<(StoredFilePictureResponse Picture, bool Created)> SetCharacterPictureAsync(Guid id, Guid characterId,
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
    public async Task RemoveCharacterPictureAsync(Guid id, Guid characterId, CancellationToken ct = default)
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

    private IQueryable<CampaignCharacter> CharactersInCampaign(Guid id) => context.CampaignCharacters
        .Where(character => character.Participant.CampaignId == id);

    private async Task<(Campaign Campaign, User Actor, CampaignParticipant Participant)> LoadCharacterOwnerAsync(
        Guid id, CancellationToken ct)
    {
        var actorId = authContext.GetUserIdOrThrow();
        var (campaign, actor) = await LoadGroupAsync(id, actorId, ct);
        if (campaign.MasterAssignments.Single().UserId == actorId)
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        RequireNotEndedCampaign(campaign);
        return (campaign, actor, GetParticipant(campaign, actorId));
    }

    private async Task<(CampaignCharacter Character, string UserId)> LoadOwnedCharacterForWriteAsync(Guid id,
        Guid characterId, CancellationToken ct)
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

    private Task<StoredFile> LoadCharacterPictureAsync(Guid id, CancellationToken ct) =>
        context.StoredFiles.SingleAsync(file => file.Id == id && file.Kind == StoredFileKind.Picture, ct);

    /// <inheritdoc />
    public async Task<Guid> RecordSessionAsync(Guid id, DateOnly occurrenceDate, IDbContextTransaction transaction,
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
            await AdvanceCampaignVersionsAsync([campaign], ct);
            var sessionId = AddSession(id, occurrenceDate);
            await context.SaveChangesAsync(ct);
            return sessionId;
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task<CampaignSessionResponse> AssignSessionDateAsync(Guid id, Guid sessionId,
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
            RequireCampaignManager(campaign, actorId);
            var sessions = context.CampaignSessions.Where(session => session.CampaignId == id && session.Id == sessionId);
            var session = await sessions.SingleOrDefaultAsync(ct)
                ?? throw new NotFoundException(StringConstants.CampaignSessionNotFound);
            if (!campaign.IsOneshot)
                throw new ConflictException(StringConstants.CampaignSessionDateRequiresOneshot);

            if (session.Date != date)
            {
                if (session.Date is not null)
                    throw new ConflictException(StringConstants.CampaignSessionDateAlreadyAssigned);
                if (campaign.Status != CampaignStatus.Ongoing)
                    throw new ConflictException(StringConstants.CampaignSessionDateRequiresOngoing);

                RequireSessionDateOnOrAfterCreation(date, await GetCampaignCreationDateAsync(id, ct));
                var recipients = await CoordinateGroupWriteAsync(campaign, actor, ct);
                session.Date = date;
                await context.SaveChangesAsync(ct);
                await NotifyAsync(transaction, recipients, NotificationKind.SessionDateChanged,
                    StringConstants.CampaignSessionDateChangedTitle, StringConstants.CampaignSessionDateChangedDescription,
                    new NotificationContext { ActorUserId = actorId, CampaignId = id, SessionId = sessionId }, ct);
            }

            var result = await sessions.AsNoTracking().Select(SessionProjection(today)).SingleAsync(ct);
            await transaction.CommitAsync(ct);
            return result.ToResponse();
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.CampaignChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task<PagedResponse<CampaignSessionResponse>> QuerySessionsAsync(Guid id, CampaignSessionQueryRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var today = InstanceCalendarHelper.GetDate(timeProvider.GetUtcNow(), instanceZone);
        var sessions = context.CampaignSessions.AsNoTracking().Where(session => session.CampaignId == id)
            .Select(SessionProjection(today));
        if (request.Status is { } status)
            sessions = sessions.Where(row => row.Status == status);

        var page = await sessions.ToPagedResponseAsync(new PagedRequest { Page = request.Page, PageSize = request.PageSize },
            query => query.OrderBy(row => row.Session.Date == null).ThenByDescending(row => row.Session.Date)
                .ThenBy(row => row.Session.Id), row => row, row => row.ToResponse(), ct);
        if (page.TotalCount == 0 && !await context.Campaigns.AnyAsync(campaign => campaign.Id == id, ct))
            throw new NotFoundException(StringConstants.CampaignNotFound);

        return page;
    }

    private Expression<Func<CampaignSession, CampaignSessionRow>> SessionProjection(DateOnly today) => session =>
        new CampaignSessionRow
        {
            Session = session,
            MasterUserId = context.CampaignMasterAssignments
                .Where(assignment => assignment.CampaignId == session.CampaignId
                    && assignment.StartedOn <= session.Date
                    && (assignment.EndedOn == null || assignment.EndedOn >= session.Date)
                    && !context.CampaignMasterAssignments.Any(next => next.CampaignId == session.CampaignId
                        && next.PreviousAssignmentId == assignment.Id && next.StartedOn <= session.Date))
                .Select(assignment => assignment.UserId).SingleOrDefault(),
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

    private Guid AddSession(Guid campaignId, DateOnly? date)
    {
        var id = Guid.NewGuid();
        context.CampaignSessions.Add(new CampaignSession { Id = id, CampaignId = campaignId, Date = date });
        return id;
    }

    private Task<DateOnly> GetCampaignCreationDateAsync(Guid id, CancellationToken ct) => context.CampaignLifecycleChanges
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
        var result = await HistoryForCampaign(id)
            .ToPagedResponseAsync(page, query => query.OrderByDescending(item => item.EffectiveOn)
                .ThenByDescending(item => item.RecordedAt).ThenBy(item => item.Source).ThenBy(item => item.SourceId)
                .ThenBy(item => item.IsEnd), item => item, item => item.ToResponse(), ct);
        return result.TotalCount > 0 || await context.Campaigns.AnyAsync(campaign => campaign.Id == id, ct)
            ? result
            : null;
    }

    private IQueryable<CampaignHistoryRow> HistoryForCampaign(Guid campaignId)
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
                ActorUserId = item.Period.EndedByUserId!,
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
                ActorUserId = item.EndedByUserId!,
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
