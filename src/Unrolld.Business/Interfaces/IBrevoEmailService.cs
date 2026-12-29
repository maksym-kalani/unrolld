namespace Unrolld.Business.Interfaces;

/// <summary>Sends password-recovery emails to an SMTP relay.</summary>
public interface IBrevoEmailService
{
    /// <summary>Sends a message that contains the recovery token.</summary>
    /// <param name="recipient">The recipient email address.</param>
    /// <param name="token">The password-reset token.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the relay accepts the message.</returns>
    Task SendAsync(string recipient, string token, CancellationToken ct);
}
