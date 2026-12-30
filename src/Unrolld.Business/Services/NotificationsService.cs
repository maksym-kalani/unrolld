using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public sealed class NotificationsService(AppDbContext context, IAuthContext authContext, TimeProvider timeProvider)
    : INotificationsService
{
    private static readonly TimeSpan SeenRetention = TimeSpan.FromDays(30);
    private static readonly SortMap<Notification> SortMap =
        new SortMap<Notification>(nameof(Notification.CreatedAt), SortDirection.Desc, item => item.Id)
            .Add(nameof(Notification.CreatedAt), item => item.CreatedAt);

    /// <inheritdoc />
    public async Task<NotificationResponse> CreateAsync(CreateNotificationRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        try
        {
            await UserTrackingHelper.TrackForWriteAsync(context, request.RecipientId, ct);
            var response = await SaveNotificationAsync(request, ct);
            await transaction.CommitAsync(ct);
            return response;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(StringConstants.AccountChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public Task<NotificationResponse> CreateAsync(CreateNotificationRequest request, IDbContextTransaction transaction,
        CancellationToken ct)
    {
        RequestValidationHelper.Validate(request);
        if (context.Database.CurrentTransaction is not { } active || !ReferenceEquals(active, transaction))
            throw new InvalidOperationException("Notification creation requires the current database transaction.");

        return SaveNotificationAsync(request, ct);
    }

    private async Task<NotificationResponse> SaveNotificationAsync(CreateNotificationRequest request, CancellationToken ct)
    {
        var notification = request.ToEntity(timeProvider.GetUtcNow().UtcDateTime);
        context.Notifications.Add(notification);
        await context.SaveChangesAsync(ct);
        return notification.ToResponse();
    }

    /// <inheritdoc />
    public Task<PagedResponse<NotificationResponse>> QueryAsync(NotificationQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var recipientId = authContext.GetUserIdOrThrow();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var owned = ForRecipient(recipientId);
        var query = request.Filter == NotificationQueryRequest.Unseen ? Unseen(owned) : Available(owned, now);
        var pending = context.CampaignInvitations
            .Where(invitation => invitation.RecipientUserId == recipientId && invitation.Decision == null)
            .Select(CampaignInvitationMapper.Project(context.VisibleDirectoryUsers(now)));
        var page = new PagedRequest { Page = request.Page, PageSize = request.PageSize };
        return query.AsNoTracking().ToPagedResponseAsync(page, SortMap, item => new NotificationQueryRow
        {
            Notification = item,
            PendingInvitation = pending.FirstOrDefault(invitation => item.Kind == NotificationKind.InvitationReceived
                && invitation.Id == item.InvitationId && invitation.CampaignId == item.CampaignId),
        }, row => row.Notification.ToResponse(row.PendingInvitation), ct);
    }

    /// <inheritdoc />
    public Task<int> CountUnseenAsync(CancellationToken ct = default) => Unseen(ForRecipient()).CountAsync(ct);

    /// <inheritdoc />
    public async Task MarkAsSeenAsync(MarkNotificationsAsSeenRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var ids = request.NotificationIds.Distinct().ToArray();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var selected = Available(ForRecipient(), now).Where(item => ids.Contains(item.Id));
        var changed = await Unseen(selected)
            .Where(item => selected.Count(candidate => candidate.RecipientId == item.RecipientId) == ids.Length)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.SeenAt, now), ct);
        if (changed == 0 && await selected.CountAsync(item => item.SeenAt != null, ct) != ids.Length)
            throw new NotFoundException(StringConstants.NotificationSelectionNotFound);
    }

    /// <inheritdoc />
    public Task DeleteExpiredAsync(CancellationToken ct = default)
    {
        var cutoff = timeProvider.GetUtcNow().UtcDateTime - SeenRetention;
        return context.Notifications.Where(item => item.SeenAt <= cutoff).ExecuteDeleteAsync(ct);
    }

    private IQueryable<Notification> ForRecipient(long? recipient = null)
    {
        var recipientId = recipient ?? authContext.GetUserIdOrThrow();
        return context.Notifications.Where(item => item.RecipientId == recipientId);
    }

    private static IQueryable<Notification> Unseen(IQueryable<Notification> query) =>
        query.Where(item => item.SeenAt == null);

    private static IQueryable<Notification> Available(IQueryable<Notification> query, DateTime now)
    {
        var cutoff = now - SeenRetention;
        return query.Where(item => item.SeenAt == null || item.SeenAt > cutoff);
    }
}
