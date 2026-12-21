namespace Unrolld.Business.Interfaces;

/// <summary>
/// Provides the current request's account identity and authorization.
/// </summary>
public interface IAuthContext
{
    /// <summary>
    /// Gets the account ID from the current request.
    /// </summary>
    /// <value>The account ID, or null when no subject claim is available.</value>
    string? UserId { get; }

    /// <summary>
    /// Gets the security stamp from the authenticated bearer proof.
    /// </summary>
    /// <value>The bearer security stamp, or null when it is absent.</value>
    string? SecurityStamp { get; }

    /// <summary>
    /// Checks a named policy against the current authenticated principal.
    /// </summary>
    /// <param name="policy">The registered authorization policy name.</param>
    /// <returns>True when the policy permits access; otherwise, false.</returns>
    Task<bool> IsAuthorizedAsync(string policy);
}
