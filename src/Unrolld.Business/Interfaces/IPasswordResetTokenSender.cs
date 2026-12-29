using Unrolld.Data.Entities;

namespace Unrolld.Business.Interfaces;

/// <summary>Queues or logs password-reset tokens.</summary>
public interface IPasswordResetTokenSender
{
    /// <summary>Processes a token with the configured notification mode.</summary>
    /// <param name="recipient">The tracked recipient account.</param>
    /// <param name="token">The password-reset token.</param>
    /// <param name="expiresAt">The UTC expiry for queued delivery.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after request-time processing.</returns>
    Task SendPasswordResetTokenAsync(User recipient, string token, DateTime expiresAt,
        CancellationToken ct = default);
}
