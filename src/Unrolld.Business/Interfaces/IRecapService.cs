using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Recaps;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Generates due yearly recaps and reads the caller's stored recaps.
/// </summary>
public interface IRecapService
{
    /// <summary>
    /// Returns a page of the caller's stored recaps, newest issue first.
    /// </summary>
    /// <param name="request">Page controls and the optional issue year.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The requested page of stored results.</returns>
    Task<PagedResponse<UserRecapResponse>> QueryAsync(RecapQueryRequest request, CancellationToken ct = default);

    /// <summary>
    /// Generates missing recaps for due issues without an HTTP caller.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the current attempt finishes.</returns>
    Task GenerateDueAsync(CancellationToken ct = default);
}
