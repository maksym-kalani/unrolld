using Unrolld.Business.Models.Auth;

namespace Unrolld.Business.Interfaces;

/// <summary>
/// Provides account registration, authentication, credentials, and role assignment.
/// </summary>
public interface IAuthService
{
    /// <summary>
    /// Creates an account and issues access and refresh tokens.
    /// </summary>
    /// <param name="request">The account details and password.</param>
    /// <returns>The issued tokens and access-token expiry time.</returns>
    Task<AuthResponse> RegisterAsync(RegisterRequest request);

    /// <summary>
    /// Checks account credentials and issues access and refresh tokens.
    /// Ban details require a valid password when the account is locked.
    /// </summary>
    /// <param name="request">The account name and password.</param>
    /// <returns>The issued tokens and access-token expiry time.</returns>
    Task<AuthResponse> LoginAsync(LoginRequest request);

    /// <summary>
    /// Replaces an active refresh token and issues new tokens.
    /// Reuse of a rotated token revokes the account's active refresh tokens.
    /// </summary>
    /// <param name="request">The refresh token to replace.</param>
    /// <returns>The issued tokens and access-token expiry time.</returns>
    Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request);

    /// <summary>
    /// Revokes an active refresh token owned by the current account.
    /// </summary>
    /// <param name="request">The refresh token to revoke.</param>
    /// <returns>A task that completes when the token is revoked.</returns>
    Task RevokeRefreshTokenAsync(RefreshTokenRequest request);

    /// <summary>
    /// Ensures that the account identified by ID has the recognized role.
    /// </summary>
    /// <param name="request">The account ID and role to assign.</param>
    /// <returns>True for a new membership; false when the membership already exists.</returns>
    Task<bool> AssignRoleAsync(AssignRoleRequest request);

    /// <summary>
    /// Sends a password-reset token through the notification service for a known email address.
    /// Returns without notification when the address is unknown.
    /// </summary>
    /// <param name="request">The account email address.</param>
    /// <returns>A task that completes after the recovery request is processed.</returns>
    Task ForgotPasswordAsync(ForgotPasswordRequest request);

    /// <summary>
    /// Resets an account password with a valid reset token and revokes active refresh tokens.
    /// </summary>
    /// <param name="request">The email address, reset token, and new password.</param>
    /// <returns>A task for the password reset and refresh-token revocation.</returns>
    Task ResetPasswordAsync(ResetPasswordRequest request);

    /// <summary>
    /// Changes the current account's password and revokes its active refresh tokens.
    /// Failed current-password checks count toward account lockout.
    /// </summary>
    /// <param name="request">The current password and replacement password.</param>
    /// <returns>A task for the password change and refresh-token revocation.</returns>
    Task ChangePasswordAsync(ChangePasswordRequest request);
}
