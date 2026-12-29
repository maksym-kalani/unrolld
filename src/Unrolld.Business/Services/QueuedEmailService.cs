using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Extensions;
using Unrolld.Business.Interfaces;
using Unrolld.Data;

namespace Unrolld.Business.Services;

internal sealed class QueuedEmailService(
    AppDbContext dbContext,
    IDataProtectionProvider protection,
    IBrevoEmailService mail,
    TimeProvider timeProvider,
    ILogger<QueuedEmailService> logger) : IQueuedEmailService
{
    private const int BatchSize = 10;

    /// <inheritdoc />
    public async Task DeliverAsync(CancellationToken ct)
    {
        var pending = await dbContext.PendingEmails.AsNoTracking()
            .OrderBy(email => email.LastAttemptAt ?? DateTime.MinValue)
            .ThenBy(email => email.Id)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var email in pending)
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var row = dbContext.PendingEmails.Where(candidate => candidate.Id == email.Id);
            if (await row.ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.LastAttemptAt, now), ct) == 0)
                continue;

            var recipient = await dbContext.Users.AsNoTracking()
                .Where(user => user.Id == email.RecipientId && user.DeletedAt == null
                    && !dbContext.UserBans.Active(now).Any(ban => ban.UserId == user.Id))
                .Select(user => user.Email)
                .SingleOrDefaultAsync(ct);
            if (email.ExpiresAt <= timeProvider.GetUtcNow().UtcDateTime)
            {
                await row.ExecuteDeleteAsync(ct);
                continue;
            }

            if (string.IsNullOrWhiteSpace(recipient))
                continue;

            try
            {
                var token = protection.CreateProtector(EmailPasswordResetTokenService.ProtectionPurpose)
                    .Unprotect(email.ProtectedToken);
                await mail.SendAsync(recipient, token, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Recovery email {PendingEmailId} could not be sent", email.Id);
                continue;
            }

            ct.ThrowIfCancellationRequested();
            await row.ExecuteDeleteAsync(ct);
        }
    }
}
