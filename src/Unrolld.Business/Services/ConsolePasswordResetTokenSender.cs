using Microsoft.Extensions.Logging;
using Unrolld.Business.Interfaces;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public sealed class ConsolePasswordResetTokenSender(ILogger<ConsolePasswordResetTokenSender> logger) : IPasswordResetTokenSender
{
    public static readonly EventId FallbackEvent = new(193, nameof(FallbackEvent));

    /// <inheritdoc />
    public Task SendPasswordResetTokenAsync(User recipient, string token, DateTime expiresAt,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        logger.LogWarning(FallbackEvent, "Password reset token for {Email}: {Token}", recipient.Email, token);
        return Task.CompletedTask;
    }
}
