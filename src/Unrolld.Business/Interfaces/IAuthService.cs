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
    /// Adds a recognized role to an account that does not already have it.
    /// </summary>
    /// <param name="request">The account name and role to add.</param>
    /// <returns>A task that completes when the role is assigned.</returns>
    Task AssignRoleAsync(AssignRoleRequest request);

    /// <summary>
    /// Requests synchronous notification only for a known account without a ban or deletion.
    /// Unknown, restricted, and notification-failure outcomes return without disclosure.
    /// </summary>
    /// <param name="request">The account email address.</param>
    /// <returns>A task that completes after the recovery request is processed.</returns>
    Task ForgotPasswordAsync(ForgotPasswordRequest request);

    /// <summary>
    /// Validates password policy before lookup and resets an eligible account with valid proof.
    /// Atomically clears failed-password lockout and ends all access without new credentials.
    /// </summary>
    /// <param name="request">The email address, reset token, and new password.</param>
    /// <returns>A task that completes after the reset and termination commit.</returns>
    Task ResetPasswordAsync(ResetPasswordRequest request);

    /// <summary>
    /// Atomically changes the eligible current account's password and ends all access.
    /// Failed current-password checks persist before failure. No new credentials are issued.
    /// </summary>
    /// <param name="request">The current password and replacement password.</param>
    /// <returns>A task that completes after the change and termination commit.</returns>
    Task ChangePasswordAsync(ChangePasswordRequest request);
}
