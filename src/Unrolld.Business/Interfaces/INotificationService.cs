namespace Unrolld.Business.Interfaces;

/// <summary>
/// Provides account-recovery notifications.
/// </summary>
public interface INotificationService
{
    /// <summary>
    /// Processes a password-reset notification for the destination.
    /// The console implementation logs the request without its token and does not send email.
    /// </summary>
    /// <param name="email">The destination email address.</param>
    /// <param name="token">The password-reset token.</param>
    /// <returns>A task that completes when the notification is processed.</returns>
    Task SendPasswordResetTokenAsync(string email, string token);
}
