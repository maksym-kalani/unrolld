using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

internal sealed class EmailPasswordResetTokenService(
    AppDbContext dbContext,
    IDataProtectionProvider protection,
    TimeProvider timeProvider,
    ILogger<EmailPasswordResetTokenService> logger) : IPasswordResetTokenSender
{
    internal const string ProtectionPurpose = "Unrolld.PendingRecoveryEmail.v1";

    /// <inheritdoc />
    public async Task SendPasswordResetTokenAsync(User recipient, string token, DateTime expiresAt,
        CancellationToken ct = default)
    {
        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
            await UserTrackingHelper.TrackForWriteAsync(dbContext, recipient, ct);
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var pending = dbContext.PendingEmails.Where(email => email.RecipientId == recipient.Id);
            if (expiresAt <= now || await pending.AnyAsync(email => email.ExpiresAt > now, ct)
                || await dbContext.UserBans.Active(now).AnyAsync(ban => ban.UserId == recipient.Id, ct))
                return;

            await pending.Where(email => email.ExpiresAt <= now).ExecuteDeleteAsync(ct);
            dbContext.PendingEmails.Add(new PendingEmail
            {
                RecipientId = recipient.Id,
                ProtectedToken = protection.CreateProtector(ProtectionPurpose).Protect(token),
                ExpiresAt = expiresAt,
            });
            await dbContext.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or NpgsqlException or TimeoutException or CryptographicException
            || ex is InvalidOperationException { InnerException: DbUpdateException or NpgsqlException or TimeoutException })
        {
            logger.LogError(ex, "Could not queue recovery email");
        }
    }
}
