using Unrolld.Business.Models.Auth;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Provides account registration, authentication, credentials, and role assignment.
/// </summary>
public interface IAuthService
{
    /// <summary>
    /// Creates an account and issues tokens. Same-origin web registration also signs in the browser.
    /// </summary>
    /// <param name="request">The account details and password.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The issued tokens and access-token expiry time.</returns>
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default);

    /// <summary>
    /// Issues access and refresh tokens to an eligible account after password verification.
    /// Ban details require a valid password.
    /// </summary>
    /// <param name="request">The account name and password.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The issued tokens and access-token expiry time.</returns>
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);

    /// <summary>
    /// Issues tokens for an eligible account with a valid Identity session.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The issued tokens and access-token expiry time.</returns>
    Task<AuthResponse> RestoreBrowserSessionAsync(CancellationToken ct = default);

    /// <summary>
    /// Replaces an active refresh token for an eligible account.
    /// Reuse of a rotated token before its original expiry ends access on all devices.
    /// </summary>
    /// <param name="request">The refresh token to replace.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The issued tokens and access-token expiry time.</returns>
    Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken ct = default);

    /// <summary>
    /// Ends access on all devices for the authenticated account.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when termination commits.</returns>
    Task LogoutAsync(CancellationToken ct = default);

    /// <summary>
    /// Adds a role to another non-deleted account for a trusted current Admin.
    /// Commits each new membership with its actor-attributed administrative audit.
    /// </summary>
    /// <param name="request">The account ID and role to assign.</param>
    /// <param name="ct">The cancellation token for the membership and audit transaction.</param>
    /// <returns>True for a new membership; false when the membership already exists.</returns>
    Task<bool> AssignRoleAsync(AssignRoleRequest request, CancellationToken ct = default);

    /// <summary>
    /// Queues or logs a password-reset token for an eligible account.
    /// </summary>
    /// <param name="request">The account email address.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after request-time processing.</returns>
    Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct = default);

    /// <summary>
    /// Resets an account password with a valid reset token and revokes active refresh tokens.
    /// </summary>
    /// <param name="request">The email address, reset token, and new password.</param>
    /// <param name="ct">The cancellation token for the password and revocation transaction.</param>
    /// <returns>A task for the password reset and refresh-token revocation.</returns>
    Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default);

    /// <summary>
    /// Changes the current account's password and revokes its active refresh tokens.
    /// Failed current-password checks count toward account lockout.
    /// </summary>
    /// <param name="request">The current password and replacement password.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task for the password change and refresh-token revocation.</returns>
    Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default);
}
