namespace Unrolld.Business.Interfaces;

/// <summary>
/// Provides the current request's account identity and role checks.
/// </summary>
public interface IAuthContext
{
    /// <summary>
    /// Gets the account ID from the current request.
    /// </summary>
    /// <value>The account ID, or null when no subject claim is available.</value>
    string? UserId { get; }

    /// <summary>
    /// Checks a role on the authenticated request principal.
    /// </summary>
    /// <param name="role">The exact role name to check.</param>
    /// <returns>True if the authenticated principal has the role; otherwise, false.</returns>
    bool HasRole(string role);
}
