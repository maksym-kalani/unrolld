using Microsoft.EntityFrameworkCore.Storage;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Creates notifications, manages the current recipient's notifications, and removes expired rows.
/// </summary>
public interface INotificationsService
{
    /// <summary>Creates an unseen notification for an existing recipient.</summary>
    /// <param name="request">The recipient, notification text, kind, and context.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The saved notification.</returns>
    Task<NotificationResponse> CreateAsync(CreateNotificationRequest request, CancellationToken ct = default);

    /// <summary>Saves an unseen notification without committing the supplied transaction.</summary>
    /// <param name="request">The notification for a recipient already coordinated by the caller.</param>
    /// <param name="transaction">The current transaction on the shared database context.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The notification saved in the transaction.</returns>
    Task<NotificationResponse> CreateAsync(CreateNotificationRequest request, IDbContextTransaction transaction,
        CancellationToken ct);

    /// <summary>Lists the current recipient's notifications in newest-first order.</summary>
    /// <param name="request">The page controls and notification filter.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The requested page and its pagination data.</returns>
    Task<PagedResponse<NotificationResponse>> QueryAsync(NotificationQueryRequest request, CancellationToken ct = default);

    /// <summary>Counts unseen notifications for the current recipient.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The unseen count.</returns>
    Task<int> CountUnseenAsync(CancellationToken ct = default);

    /// <summary>
    /// Marks the full selection as seen if all notifications are available to the recipient.
    /// </summary>
    /// <param name="request">The selected notification identifiers.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after the update.</returns>
    Task MarkAsSeenAsync(MarkNotificationsAsSeenRequest request, CancellationToken ct = default);

    /// <summary>Deletes seen notifications at or beyond their retention limit.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after deletion.</returns>
    Task DeleteExpiredAsync(CancellationToken ct = default);
}
