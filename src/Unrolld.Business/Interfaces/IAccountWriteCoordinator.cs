using Unrolld.Business.Services;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Coordinates atomic account writes with at most twelve complete optimistic attempts.
/// </summary>
public interface IAccountWriteCoordinator
{
    /// <summary>
    /// Runs an attempt with fresh tracked state and commits its outcome before return or rejection.
    /// Retries EF and Identity concurrency failures; exhaustion returns a safe conflict.
    /// </summary>
    /// <typeparam name="T">The committed response type.</typeparam>
    /// <param name="attempt">The complete operation, including fresh checks and writes.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The committed successful value.</returns>
    Task<T> ExecuteAsync<T>(Func<Task<AccountWriteOutcome<T>>> attempt, CancellationToken ct = default);

    /// <summary>
    /// Runs and commits a complete operation with no response value.
    /// </summary>
    /// <param name="attempt">The complete operation, including fresh checks and writes.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after commit.</returns>
    Task ExecuteAsync(Func<Task> attempt, CancellationToken ct = default);

    /// <summary>
    /// Enrolls an account read or write dependency and advances its separate concurrency revision.
    /// Enrolls shared availability when a current Admin's eligibility can change.
    /// </summary>
    /// <param name="user">The freshly tracked account.</param>
    /// <param name="affectsAdminAvailability">Whether Admin eligibility can change.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after enrollment.</returns>
    Task TouchAsync(AppUser user, bool affectsAdminAvailability = false, CancellationToken ct = default);

    /// <summary>
    /// Enrolls shared persisted availability before the operation reads the working Admin set.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after enrollment.</returns>
    Task TouchAdminAvailabilityAsync(CancellationToken ct = default);

    /// <summary>
    /// Loads and enrolls the actor, then validates current bearer proof and account restrictions.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The current eligible actor.</returns>
    Task<AppUser> GetActorAsync(CancellationToken ct = default);

    /// <summary>
    /// Rejects a deleted, banned, or failed-password-locked account.
    /// </summary>
    /// <param name="user">The freshly tracked account.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the account is eligible.</returns>
    Task EnsureEligibleAsync(AppUser user, CancellationToken ct = default);

    /// <summary>
    /// Checks deletion and active bans without excluding failed-password-locked recovery accounts.
    /// </summary>
    /// <param name="user">The freshly tracked account.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True when independent restrictions permit recovery.</returns>
    Task<bool> IsRecoveryEligibleAsync(AppUser user, CancellationToken ct = default);
}
