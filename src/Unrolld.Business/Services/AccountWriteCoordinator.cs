using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public sealed class AccountWriteCoordinator(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    IAuthContext authContext,
    TimeProvider timeProvider) : IAccountWriteCoordinator
{
    public const int MaximumAttempts = 12;
    private readonly HashSet<string> _participants = [];

    /// <inheritdoc />
    public async Task<T> ExecuteAsync<T>(Func<Task<AccountWriteOutcome<T>>> attempt, CancellationToken ct = default)
    {
        for (int number = 1; number <= MaximumAttempts; number++)
        {
            dbContext.ChangeTracker.Clear();
            _participants.Clear();
            AccountWriteOutcome<T> outcome;
            await using (var transaction = await dbContext.Database.BeginTransactionAsync(ct))
            {
                try
                {
                    outcome = await attempt();
                    await dbContext.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                }
                catch (DbUpdateConcurrencyException)
                {
                    bool rolledBack = await TryRollbackAsync(transaction, ct);
                    dbContext.ChangeTracker.Clear();
                    if (!rolledBack)
                        throw;
                    if (number < MaximumAttempts)
                        continue;
                    throw new ConflictException(StringConstants.AccountWriteConflict);
                }
                catch
                {
                    await TryRollbackAsync(transaction, ct);
                    dbContext.ChangeTracker.Clear();
                    throw;
                }
            }
            return outcome.GetValue();
        }
        throw new ConflictException(StringConstants.AccountWriteConflict);
    }

    /// <inheritdoc />
    public Task ExecuteAsync(Func<Task> attempt, CancellationToken ct = default) => ExecuteAsync(async () =>
    {
        await attempt();
        return new AccountWriteOutcome<bool>(true);
    }, ct);

    /// <inheritdoc />
    public async Task TouchAsync(AppUser user, bool affectsAdminAvailability = false, CancellationToken ct = default)
    {
        if (_participants.Add(user.Id))
            user.WriteRevision = Guid.NewGuid();
        if (affectsAdminAvailability && await userManager.IsInRoleAsync(user, AppRoles.Admin))
            await TouchAdminAvailabilityAsync(ct);
    }

    /// <inheritdoc />
    public async Task TouchAdminAvailabilityAsync(CancellationToken ct = default)
    {
        var availability = await dbContext.AdminAvailability.SingleAsync(ct);
        availability.Revision = Guid.NewGuid();
    }

    /// <inheritdoc />
    public async Task<AppUser> GetActorAsync(CancellationToken ct = default)
    {
        var userId = authContext.GetUserIdOrThrow();
        RequestValidationHelper.ValidateId(userId);
        var user = await userManager.FindByIdAsync(userId)
            ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);
        if (authContext.SecurityStamp is null || authContext.SecurityStamp != user.SecurityStamp)
            throw new AuthenticationException(StringConstants.AuthenticationRequired);
        await TouchAsync(user, ct: ct);
        await EnsureEligibleAsync(user, ct);
        return user;
    }

    /// <inheritdoc />
    public async Task EnsureEligibleAsync(AppUser user, CancellationToken ct = default)
    {
        if (!await IsRecoveryEligibleAsync(user, ct) || await userManager.IsLockedOutAsync(user))
            throw new AuthenticationException(StringConstants.AuthenticationRequired);
    }

    /// <inheritdoc />
    public async Task<bool> IsRecoveryEligibleAsync(AppUser user, CancellationToken ct = default) =>
        !user.IsDeleted && !await dbContext.UserBans.ActiveForUser(user.Id, timeProvider.GetUtcNow().UtcDateTime).AnyAsync(ct);

    private static async Task<bool> TryRollbackAsync(IDbContextTransaction transaction, CancellationToken ct)
    {
        try
        {
            await transaction.RollbackAsync(ct);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static void EnsureSucceeded(IdentityResult result)
    {
        if (result.Succeeded)
            return;
        if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
            throw new DbUpdateConcurrencyException();
        throw new BusinessValidationException(string.Join(", ", result.Errors.Select(error => error.Description)));
    }
}
