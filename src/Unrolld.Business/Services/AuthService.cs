using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Unrolld.Business.Configuration;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class AuthService(
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager,
    AppDbContext dbContext,
    IOptions<JwtSettings> jwtSettings,
    INotificationService notificationService,
    IAuthContext authContext,
    ILogger<AuthService> logger,
    TimeProvider timeProvider) : IAuthService
{
    private readonly JwtSettings _jwtSettings = jwtSettings.Value;

    /// <inheritdoc />
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.UserName), nameof(request.UserName));
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeEmail(request.Email), nameof(request.Email));
        var user = new AppUser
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

        await userManager.AddToRoleAsync(user, AppRoles.User);

        return await GenerateAuthResponseAsync(user);
    }

    /// <inheritdoc />
    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.UserName), nameof(request.UserName));
        var originalUser = await userManager.FindByNameAsync(request.UserName);
        var originalStamp = originalUser?.SecurityStamp;
        var result = await signInManager.PasswordSignInAsync(
            request.UserName, request.Password, isPersistent: false, lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            var lockedUser = await userManager.FindByNameAsync(request.UserName);

            if (lockedUser is null || !await userManager.CheckPasswordAsync(lockedUser, request.Password))
                throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);

            var activeBan = await dbContext.UserBans
                .ActiveForUser(lockedUser.Id, DateTime.UtcNow)
                .OrderByDescending(b => b.BannedAt)
                .FirstOrDefaultAsync();

            if (activeBan is null)
                throw new AuthenticationException(StringConstants.AccountLockedOut);

            throw new AuthenticationException(activeBan.BannedUntil is null
                ? StringConstants.BannedPermanently.Format(activeBan.Reason)
                : StringConstants.BannedTemporarily.Format(activeBan.BannedUntil, activeBan.Reason));
        }

        if (!result.Succeeded)
            throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);

        var user = await userManager.FindByNameAsync(request.UserName)
            ?? throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);

        var originalPasswordHash = user.PasswordHash;
        return await WriteCredentialsAsync(async () =>
        {
            var current = await userManager.FindByIdAsync(user.Id)
                ?? throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);
            if (originalUser is null || current.SecurityStamp != originalStamp
                || current.PasswordHash != originalPasswordHash)
                throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);
            await EnsureEligibleAsync(current, revealBan: true);
            EnsureCredentialWrite(await userManager.UpdateAsync(current));
            return await GenerateAuthResponseAsync(current);
        });
    }

    /// <inheritdoc />
    public async Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request)
    {
        RequestValidationHelper.Validate(request);
        var tokenHash = HashToken(request.RefreshToken);
        string? userId = null;
        string? originalStamp = null;
        var response = await WriteCredentialsAsync<AuthResponse?>(async () =>
        {
            var storedToken = await dbContext.RefreshTokens
                .Include(r => r.User)
                .FirstOrDefaultAsync(r => r.Token == tokenHash);

            var now = timeProvider.GetUtcNow().UtcDateTime;
            if (storedToken is not null && now < storedToken.ExpiresAt && storedToken.IsRevoked
                && storedToken.RevokeReason == RevokeReason.Rotated)
            {
                EnsureCredentialWrite(await userManager.UpdateSecurityStampAsync(storedToken.User));
                await RefreshTokenOps.RevokeAllActiveAsync(dbContext, storedToken.UserId);
                return null;
            }

            if (storedToken is null || now >= storedToken.ExpiresAt || storedToken.IsRevoked)
                throw new AuthenticationException(StringConstants.InvalidOrExpiredRefreshToken);

            originalStamp ??= storedToken.User.SecurityStamp;
            if (storedToken.User.SecurityStamp != originalStamp)
                throw new AuthenticationException(StringConstants.InvalidOrExpiredRefreshToken);
            await EnsureEligibleAsync(storedToken.User);
            userId = storedToken.UserId;
            storedToken.RevokedAt = now;
            storedToken.RevokeReason = RevokeReason.Rotated;
            EnsureCredentialWrite(await userManager.UpdateAsync(storedToken.User));
            return await GenerateAuthResponseAsync(storedToken.User);
        });

        if (response is null)
            throw new AuthenticationException(StringConstants.TokenReuseDetected);

        try
        {
            using var cleanupTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var staleTokens = await dbContext.RefreshTokens
                .Where(r => r.UserId == userId &&
                    (r.ExpiresAt <= now ||
                     (r.RevokedAt != null && r.RevokeReason != RevokeReason.Rotated)))
                .OrderBy(r => r.ExpiresAt).ThenBy(r => r.Id).Take(100)
                .ToListAsync(cleanupTimeout.Token);
            dbContext.RefreshTokens.RemoveRange(staleTokens);
            await dbContext.SaveChangesAsync(cleanupTimeout.Token);
        }
        catch (Exception exception)
        {
            dbContext.ChangeTracker.Clear();
            logger.LogWarning(exception, "Refresh credential cleanup failed for account {UserId}", userId);
        }

        return response;
    }

    /// <inheritdoc />
    public async Task RevokeRefreshTokenAsync()
    {
        var userId = authContext.GetUserIdOrThrow();
        RequestValidationHelper.ValidateId(userId);
        string? originalStamp = null;
        await WriteCredentialsAsync(async () =>
        {
            var user = await userManager.FindByIdAsync(userId)
                ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);
            originalStamp ??= user.SecurityStamp;
            if (originalStamp != user.SecurityStamp)
                throw new AuthenticationException(StringConstants.AuthenticationRequired);
            EnsureCredentialWrite(await userManager.UpdateSecurityStampAsync(user));
            await RefreshTokenOps.RevokeAllActiveAsync(dbContext, user.Id);
            return true;
        });
    }

    /// <inheritdoc />
    public async Task AssignRoleAsync(AssignRoleRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.UserName), nameof(request.UserName));
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.Role), nameof(request.Role));
        var user = await userManager.FindByNameAsync(request.UserName)
            ?? throw new NotFoundException(StringConstants.UserNotFound.Format(request.UserName));

        if (await userManager.IsInRoleAsync(user, request.Role))
            throw new ConflictException(StringConstants.UserAlreadyHasRole.Format(request.Role));

        var result = await userManager.AddToRoleAsync(user, request.Role);
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            throw new BusinessValidationException(errors);
        }
    }

    /// <inheritdoc />
    public async Task ForgotPasswordAsync(ForgotPasswordRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeEmail(request.Email), nameof(request.Email));
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
            return;

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        await notificationService.SendPasswordResetTokenAsync(request.Email, token);
    }

    /// <inheritdoc />
    public async Task ResetPasswordAsync(ResetPasswordRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeEmail(request.Email), nameof(request.Email));
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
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

        await RefreshTokenOps.RevokeAllActiveAsync(dbContext, user.Id);
    }

    /// <inheritdoc />
    public async Task ChangePasswordAsync(ChangePasswordRequest request)
    {
        RequestValidationHelper.Validate(request);
        var user = await GetCurrentUserAsync();

        var passwordErrors = new List<string>();
        foreach (var validator in userManager.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(userManager, user, request.NewPassword);
            if (!validation.Succeeded)
                passwordErrors.AddRange(validation.Errors.Select(e => e.Description));
        }

        if (passwordErrors.Count > 0)
            throw new PasswordValidationException(passwordErrors);

        var signInResult = await signInManager.CheckPasswordSignInAsync(
            user, request.CurrentPassword, lockoutOnFailure: true);

        if (signInResult.IsLockedOut)
            throw new AuthenticationException(StringConstants.AccountLockedOut);

        if (!signInResult.Succeeded)
            throw new AuthenticationException(StringConstants.IncorrectCurrentPassword);

        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var result = await userManager.ChangePasswordAsync(
            user, request.CurrentPassword, request.NewPassword);

        if (!result.Succeeded)
            throw new PasswordValidationException(result.Errors.Select(e => e.Description));

        await RefreshTokenOps.RevokeAllActiveAsync(dbContext, user.Id);

        await transaction.CommitAsync();
    }

    private async Task EnsureEligibleAsync(AppUser user, bool revealBan = false)
    {
        if (user.DeletedAt is not null || await userManager.IsLockedOutAsync(user))
            throw new AuthenticationException(StringConstants.AuthenticationRequired);
        var activeBan = await dbContext.UserBans.ActiveForUser(user.Id, DateTime.UtcNow)
            .OrderByDescending(b => b.BannedAt).FirstOrDefaultAsync();
        if (activeBan is null)
            return;
        if (!revealBan)
            throw new AuthenticationException(StringConstants.AuthenticationRequired);
        throw new AuthenticationException(activeBan.BannedUntil is null
            ? StringConstants.BannedPermanently.Format(activeBan.Reason)
            : StringConstants.BannedTemporarily.Format(activeBan.BannedUntil, activeBan.Reason));
    }

    private async Task<T> WriteCredentialsAsync<T>(Func<Task<T>> write)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            try
            {
                var response = await write();
                await transaction.CommitAsync();
                return response;
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync();
            }
        }

        throw new ConflictException(StringConstants.AccountWriteConflict);
    }

    private static void EnsureCredentialWrite(IdentityResult result)
    {
        if (result.Succeeded)
            return;
        if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
            throw new DbUpdateConcurrencyException();
        throw new ConflictException(StringConstants.AccountWriteConflict);
    }

    private async Task<AppUser> GetCurrentUserAsync() =>
        await userManager.FindByIdAsync(authContext.GetUserIdOrThrow())
        ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);

    private async Task<AuthResponse> GenerateAuthResponseAsync(AppUser user)
    {
        var accessToken = await GenerateAccessTokenAsync(user);
        var (_, rawToken) = await GenerateRefreshTokenAsync(user);

        return new AuthResponse
        {
            AccessToken = accessToken,
            RefreshToken = rawToken,
            ExpiresAt = DateTime.UtcNow.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes)
        };
    }

    private async Task<string> GenerateAccessTokenAsync(AppUser user)
    {
        var roles = await userManager.GetRolesAsync(user);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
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

        var token = new JwtSecurityToken(
            issuer: _jwtSettings.Issuer,
            audience: _jwtSettings.Audience,
            claims: claims,
            expires: expiration,
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<(RefreshToken Entity, string RawToken)> GenerateRefreshTokenAsync(AppUser user)
    {
        var maxSessions = _jwtSettings.MaxActiveSessionsPerUser;
        var activeTokens = await dbContext.RefreshTokens
            .Where(r => r.UserId == user.Id && r.RevokedAt == null && r.ExpiresAt > DateTime.UtcNow)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();

        if (activeTokens.Count >= maxSessions)
        {
            var tokensToRevoke = activeTokens.Skip(maxSessions - 1);
            foreach (var token in tokensToRevoke)
            {
                token.RevokedAt = DateTime.UtcNow;
                token.RevokeReason = RevokeReason.SecurityRevocation;
            }
        }

        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var refreshToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken(rawToken),
            ExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays),
            CreatedAt = DateTime.UtcNow,
            UserId = user.Id
        };

        dbContext.RefreshTokens.Add(refreshToken);
        await dbContext.SaveChangesAsync();

        return (refreshToken, rawToken);
    }

    private static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexStringLower(bytes);
    }
}
