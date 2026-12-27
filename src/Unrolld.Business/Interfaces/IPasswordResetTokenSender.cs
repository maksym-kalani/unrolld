namespace Unrolld.Business.Interfaces;

/// <summary>
/// Sends password-reset tokens to their destination.
/// </summary>
public interface IPasswordResetTokenSender
{
    /// <summary>
    /// Sends a password-reset token to the notification destination.
    /// The current console implementation writes it to the application log.
    /// </summary>
    /// <param name="email">The destination email address.</param>
    /// <param name="token">The password-reset token.</param>
    /// <returns>A task that completes when the notification is processed.</returns>
    Task SendPasswordResetTokenAsync(string email, string token);
}
