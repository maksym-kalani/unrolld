using Microsoft.Extensions.Logging;
using Unrolld.Business.Interfaces;

namespace Unrolld.Business.Services;

public class ConsoleNotificationService(ILogger<ConsoleNotificationService> logger) : INotificationService
{
    /// <inheritdoc />
    public Task SendPasswordResetTokenAsync(string email, string token)
    {
        logger.LogInformation("Password reset notification requested for {Email}; delivery is not configured", email);
        return Task.CompletedTask;
    }
}
