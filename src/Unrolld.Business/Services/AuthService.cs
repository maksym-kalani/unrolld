using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Unrolld.Business.Configuration;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Auth;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class AuthService(
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    AppDbContext dbContext,
    IOptions<JwtSettings> jwtSettings,
    IPasswordResetTokenSender passwordResetTokenSender,
    IAuthContext authContext,
    IOptions<DataProtectionTokenProviderOptions> tokenOptions,
    TimeProvider timeProvider,
    ILogger<AuthService> logger) : IAuthService
{
    private const int RefreshCleanupBatchSize = 10;
    private readonly JwtSettings _jwtSettings = jwtSettings.Value;

    /// <inheritdoc />
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.UserName), nameof(request.UserName));
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeEmail(request.Email), nameof(request.Email));
        AuthResponse? response = null;
        await using (var transaction = await dbContext.Database.BeginTransactionAsync())
        {
            try
            {
                var adminRole = await dbContext.Roles.SingleAsync(role => role.Name == AppRoles.Admin);
                adminRole.ConcurrencyStamp = Guid.NewGuid().ToString();
                await dbContext.SaveChangesAsync();
                var role = await dbContext.Users.AnyAsync() ? AppRoles.User : AppRoles.Admin;
                var user = new User
                {
                    UserName = request.UserName,
                    Email = request.Email,
                    CreatedAt = DateTime.UtcNow
                };

                var result = await userManager.CreateAsync(user, request.Password);
                if (!result.Succeeded)
                {
                    if (result.Errors.Any(e => e.Code == "DuplicateUserName"))
                        throw new ConflictException(StringConstants.UsernameAlreadyInUse);
                    if (result.Errors.Any(e => e.Code == "DuplicateEmail"))
                        throw new ConflictException(StringConstants.EmailAlreadyInUse);

                    var hasPasswordErrors = result.Errors.Any(e =>
                        e.Code.StartsWith("Password", StringComparison.Ordinal));
                    if (hasPasswordErrors)
                        throw new PasswordValidationException(result.Errors.Select(e => e.Description));

                    throw new BusinessValidationException(string.Join(" ", result.Errors.Select(e => e.Description)));
                }

                var membership = await userManager.AddToRoleAsync(user, role);
                if (!membership.Succeeded)
                    throw new BusinessValidationException(string.Join(", ", membership.Errors.Select(e => e.Description)));

                response = await GenerateAuthResponseAsync(user);
            }
            catch (DbUpdateConcurrencyException exception)
            {
                logger.LogWarning(exception, "Registration encountered a concurrent account change");
            }

            if (response is not null)
            {
                await transaction.CommitAsync();
                return response;
            }
        }

        var normalizedName = userManager.NormalizeName(request.UserName);
        if (await dbContext.Users.AsNoTracking().AnyAsync(user => user.NormalizedUserName == normalizedName))
            throw new ConflictException(StringConstants.UsernameAlreadyInUse);
        var normalizedEmail = userManager.NormalizeEmail(request.Email);
        if (await dbContext.Users.AsNoTracking().AnyAsync(user => user.NormalizedEmail == normalizedEmail))
            throw new ConflictException(StringConstants.EmailAlreadyInUse);
        throw new ConflictException(StringConstants.AccountChangedConcurrently);
    }

    /// <inheritdoc />
    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.UserName), nameof(request.UserName));
        var user = await userManager.FindByNameAsync(request.UserName);
        if (user is null || user.IsDeleted)
            throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);

        var activeBan = await dbContext.UserBans.ActiveForUser(user.Id, timeProvider.GetUtcNow().UtcDateTime)
            .OrderByDescending(b => b.BannedAt)
            .FirstOrDefaultAsync(ct);
        if (activeBan is not null)
        {
            if (!await userManager.CheckPasswordAsync(user, request.Password))
                throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);

            throw new AuthenticationException(activeBan.BannedUntil is null
                ? StringConstants.BannedPermanently.Format(activeBan.Reason)
                : StringConstants.BannedTemporarily.Format(activeBan.BannedUntil, activeBan.Reason));
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        var result = await signInManager.PasswordSignInAsync(
            user, request.Password, isPersistent: false, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            var discloseLockout = result.IsLockedOut && await userManager.CheckPasswordAsync(user, request.Password);
            await transaction.CommitAsync(ct);
            throw new AuthenticationException(discloseLockout
                ? StringConstants.AccountLockedOut
                : StringConstants.InvalidUsernameOrPassword);
        }

        var response = await GenerateAuthResponseAsync(user, ct);
        await transaction.CommitAsync(ct);
        return response;
    }

    /// <inheritdoc />
    public async Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var tokenHash = HashToken(request.RefreshToken);
        var storedToken = await dbContext.RefreshTokens
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.Token == tokenHash, ct);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (storedToken is null || storedToken.ExpiresAt <= now || storedToken.User.IsDeleted)
            throw new AuthenticationException(StringConstants.InvalidOrExpiredRefreshToken);

        if (storedToken.IsRevoked)
        {
            if (storedToken.RevokeReason != RevokeReason.Rotated)
                throw new AuthenticationException(StringConstants.InvalidOrExpiredRefreshToken);

            await TerminateAccessAsync(storedToken.User, now, ct);
            throw new AuthenticationException(StringConstants.TokenReuseDetected);
        }

        if (await dbContext.UserBans.ActiveForUser(storedToken.UserId, now).AnyAsync(ct))
            throw new AuthenticationException(StringConstants.InvalidOrExpiredRefreshToken);

        AuthResponse response;
        await using (var transaction = await dbContext.Database.BeginTransactionAsync(ct))
        {
            storedToken.RevokedAt = now;
            storedToken.RevokeReason = RevokeReason.Rotated;
            await dbContext.SaveChangesAsync(ct);
            response = await GenerateAuthResponseAsync(storedToken.User, ct);
            await transaction.CommitAsync(ct);
        }

        await CleanStaleRefreshTokensAsync(storedToken.UserId, ct);
        return response;
    }

    /// <inheritdoc />
    public async Task LogoutAsync(CancellationToken ct = default)
    {
        var user = await GetCurrentUserAsync();
        await TerminateAccessAsync(user, timeProvider.GetUtcNow().UtcDateTime, ct);
    }

    /// <inheritdoc />
    public async Task<bool> AssignRoleAsync(AssignRoleRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.Role), nameof(request.Role));
        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            var actor = await GetCurrentUserAsync();
            if (actor.IsDeleted)
                throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);
            if (!await authContext.IsAuthorizedAsync(AppPolicies.RequireAdmin)
                || !await userManager.IsInRoleAsync(actor, AppRoles.Admin))
                throw new AuthorizationException(StringConstants.InsufficientPermissions);

            var user = await userManager.FindByIdAsync(request.UserId.ToString(CultureInfo.InvariantCulture))
                ?? throw new NotFoundException(StringConstants.UserNotFound.Format(request.UserId));
            if (actor.Id == user.Id)
                throw new AuthorizationException(StringConstants.CannotAssignRoleToSelf);
            if (user.IsDeleted)
                throw new ConflictException(StringConstants.UserAlreadyDeleted);
            if (await userManager.IsInRoleAsync(user, request.Role))
                return false;

            var result = await userManager.AddToRoleAsync(user, request.Role);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
                    throw new ConflictException(StringConstants.AccountChangedConcurrently);
                if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.UserAlreadyInRole)))
                    return false;

                if (logger.IsEnabled(LogLevel.Warning))
                    logger.LogWarning("Role assignment failed with Identity error codes {ErrorCodes}",
                        string.Join(", ", result.Errors.Select(error => error.Code)));
                throw new BusinessValidationException(StringConstants.RoleAssignmentFailed);
            }

            dbContext.RoleAssignmentAudits.Add(new RoleAssignmentAudit
            {
                ActorUserId = actor.Id,
                TargetUserId = user.Id,
                Role = request.Role,
                AssignedAt = timeProvider.GetUtcNow().UtcDateTime
            });
            await dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
            logger.LogDebug("Assigned role {Role} to account {UserId} by account {ActorUserId}",
                request.Role, user.Id, actor.Id);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || ex.IsPostgresDeadlock()
            || StoredFileWriteHelper.IsSerializationFailure(ex)
            || ex.GetBaseException() is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "PK_AspNetUserRoles"
            })
        {
            logger.LogWarning(ex, "Role assignment encountered a concurrent account change");
            throw new ConflictException(StringConstants.AccountChangedConcurrently);
        }
    }

    /// <inheritdoc />
    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeEmail(request.Email), nameof(request.Email));
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null || user.IsDeleted || await dbContext.UserBans.Active(DateTime.UtcNow)
            .AnyAsync(ban => ban.UserId == user.Id, ct))
            return;

        var expiresAt = timeProvider.GetUtcNow().UtcDateTime + tokenOptions.Value.TokenLifespan;
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        await passwordResetTokenSender.SendPasswordResetTokenAsync(user, token, expiresAt, ct);
    }

    /// <inheritdoc />
    public async Task ResetPasswordAsync(ResetPasswordRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeEmail(request.Email), nameof(request.Email));
        await ValidateNewPasswordAsync(new User(), request.NewPassword);
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null || user.IsDeleted || await dbContext.UserBans.Active(DateTime.UtcNow)
            .AnyAsync(ban => ban.UserId == user.Id))
            throw new BusinessValidationException(StringConstants.PasswordResetFailed);

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            var hasPasswordErrors = result.Errors.Any(e =>
                e.Code.StartsWith("Password", StringComparison.Ordinal));

            if (hasPasswordErrors)
                throw new PasswordValidationException(result.Errors.Select(e => e.Description));

            throw new BusinessValidationException(StringConstants.PasswordResetFailed);
        }

        if (!(await userManager.ResetAccessFailedCountAsync(user)).Succeeded)
            throw new InvalidOperationException("Could not reset the failed-password count.");
        if (!(await userManager.SetLockoutEndDateAsync(user, null)).Succeeded)
            throw new InvalidOperationException("Could not clear the failed-password lockout.");

        await RefreshTokenHelper.RevokeAllActiveAsync(dbContext, user.Id);
        await transaction.CommitAsync();
    }

    /// <inheritdoc />
    public async Task ChangePasswordAsync(ChangePasswordRequest request)
    {
        RequestValidationHelper.Validate(request);
        var user = await GetCurrentUserAsync();

        await ValidateNewPasswordAsync(user, request.NewPassword);
        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var signInResult = await signInManager.CheckPasswordSignInAsync(
            user, request.CurrentPassword, lockoutOnFailure: true);

        if (!signInResult.Succeeded)
        {
            await transaction.CommitAsync();
            throw new AuthenticationException(signInResult.IsLockedOut
                ? StringConstants.AccountLockedOut
                : StringConstants.IncorrectCurrentPassword);
        }

        var result = await userManager.ChangePasswordAsync(
            user, request.CurrentPassword, request.NewPassword);

        if (!result.Succeeded)
            throw new PasswordValidationException(result.Errors.Select(e => e.Description));

        await RefreshTokenHelper.RevokeAllActiveAsync(dbContext, user.Id);

        await transaction.CommitAsync();
    }

    private async Task ValidateNewPasswordAsync(User user, string password)
    {
        var passwordErrors = new List<string>();
        foreach (var validator in userManager.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(userManager, user, password);
            if (!validation.Succeeded)
                passwordErrors.AddRange(validation.Errors.Select(e => e.Description));
        }

        if (passwordErrors.Count > 0)
            throw new PasswordValidationException(passwordErrors);
    }

    private async Task<User> GetCurrentUserAsync() =>
        await userManager.FindByIdAsync(authContext.GetUserIdOrThrow().ToString(CultureInfo.InvariantCulture))
        ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);

    private async Task TerminateAccessAsync(User user, DateTime now, CancellationToken ct)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        var result = await userManager.UpdateSecurityStampAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException("Could not update the account security stamp.");

        await RefreshTokenHelper.RevokeAllActiveAsync(dbContext, user.Id, now, ct);
        await transaction.CommitAsync(ct);
    }

    private async Task CleanStaleRefreshTokensAsync(long userId, CancellationToken ct)
    {
        try
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var staleTokens = await dbContext.RefreshTokens
                .Where(token => token.UserId == userId && (token.ExpiresAt <= now ||
                    (token.RevokedAt != null && token.RevokeReason != RevokeReason.Rotated)))
                .OrderBy(token => token.Id)
                .Take(RefreshCleanupBatchSize)
                .ToListAsync(ct);
            if (staleTokens.Count == 0)
                return;

            dbContext.RefreshTokens.RemoveRange(staleTokens);
            await dbContext.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            if (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                logger.LogWarning(ex, "Could not clean stale refresh tokens for account {UserId}", userId);
        }
    }

    private async Task<AuthResponse> GenerateAuthResponseAsync(User user, CancellationToken ct = default)
    {
        var token = await GenerateAccessTokenAsync(user);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        var refreshToken = await GenerateRefreshTokenAsync(user, ct);
        return AuthResponseMapper.ToResponse(accessToken, refreshToken, token.ValidTo);
    }

    private async Task<JwtSecurityToken> GenerateAccessTokenAsync(User user)
    {
        var roles = await userManager.GetRolesAsync(user);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString(CultureInfo.InvariantCulture)),
            new(JwtRegisteredClaimNames.Email, user.Email!),
            new(StringConstants.UserNameClaim, user.UserName!),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(StringConstants.SecurityStampClaim, user.SecurityStamp ?? string.Empty)
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtSettings.Key));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiration = DateTime.UtcNow.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes);

        return new JwtSecurityToken(
            issuer: _jwtSettings.Issuer,
            audience: _jwtSettings.Audience,
            claims: claims,
            expires: expiration,
            signingCredentials: creds);
    }

    private async Task<string> GenerateRefreshTokenAsync(User user, CancellationToken ct)
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var now = timeProvider.GetUtcNow().UtcDateTime;
        dbContext.RefreshTokens.Add(new RefreshToken
        {
            Token = HashToken(rawToken),
            ExpiresAt = now.AddDays(_jwtSettings.RefreshTokenExpirationDays),
            CreatedAt = now,
            UserId = user.Id
        });

        await dbContext.SaveChangesAsync(ct);
        return rawToken;
    }

    private static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexStringLower(bytes);
    }
}
