namespace Unrolld.Business.Interfaces;

/// <summary>Processes persisted recovery emails.</summary>
public interface IQueuedEmailService
{
    /// <summary>Processes a bounded batch and removes expired or accepted emails.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after the batch is processed.</returns>
    Task DeliverAsync(CancellationToken ct);
}
