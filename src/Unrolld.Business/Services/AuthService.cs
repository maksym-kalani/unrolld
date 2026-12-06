using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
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
    IAccountWriteCoordinator coordinator) : IAuthService
{
    private readonly JwtSettings _jwtSettings = jwtSettings.Value;

    /// <inheritdoc />
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.UserName), nameof(request.UserName));
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeEmail(request.Email), nameof(request.Email));
        try
        {
            return await coordinator.ExecuteAsync(async () =>
            {
                var user = new AppUser
                {
                    UserName = request.UserName,
                    Email = request.Email,
                    CreatedAt = DateTime.UtcNow,
                    WriteRevision = Guid.NewGuid()
                };
                IdentityResult result;
                try
                {
                    result = await userManager.CreateAsync(user, request.Password);
                }
                catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UserNameIndex" or "EmailIndex" } provider)
                {
                    throw new ConflictException(provider.ConstraintName == "UserNameIndex"
                        ? StringConstants.UsernameAlreadyInUse : StringConstants.EmailAlreadyInUse, exception);
                }
                if (!result.Succeeded)
                {
                    if (result.Errors.Any(e => e.Code == "DuplicateUserName"))
                        throw new ConflictException(StringConstants.UsernameAlreadyInUse);
                    if (result.Errors.Any(e => e.Code == "DuplicateEmail"))
                        throw new ConflictException(StringConstants.EmailAlreadyInUse);
                    if (result.Errors.Any(e => e.Code.StartsWith("Password", StringComparison.Ordinal)))
                        throw new PasswordValidationException(result.Errors.Select(e => e.Description));
                    if (result.Errors.Any(e => e.Code == "ConcurrencyFailure"))
                        AccountWriteCoordinator.EnsureSucceeded(result);
                    throw new BusinessValidationException(string.Join(" ", result.Errors.Select(e => e.Description)));
                }
                var membership = await userManager.AddToRoleAsync(user, AppRoles.User);
                if (!membership.Succeeded)
                {
                    if (membership.Errors.Any(e => e.Code == "ConcurrencyFailure"))
                        AccountWriteCoordinator.EnsureSucceeded(membership);
                    throw new InvalidOperationException("Default User membership assignment failed: " +
                        string.Join(", ", membership.Errors.Select(e => e.Code)));
                }
                return new AccountWriteOutcome<AuthResponse>(await GenerateAuthResponseAsync(user));
            });
        }
        catch (ConflictException exception) when (exception.InnerException is DbUpdateException
        { InnerException: PostgresException { ConstraintName: "EmailIndex" } })
        {
            bool duplicateName;
            try
            {
                var normalizedName = userManager.NormalizeName(request.UserName);
                duplicateName = await dbContext.Users.AsNoTracking()
                    .AnyAsync(user => user.NormalizedUserName == normalizedName);
            }
            catch (Exception)
            {
                throw new ConflictException(StringConstants.EmailAlreadyInUse, exception.InnerException);
            }
            if (duplicateName)
                throw new ConflictException(StringConstants.UsernameAlreadyInUse, exception.InnerException);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.UserName), nameof(request.UserName));
        string? proofStamp = null;
        string? proofUserId = null;
        return await coordinator.ExecuteAsync(async () =>
        {
            var user = await userManager.FindByNameAsync(request.UserName)
                ?? throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);
            if (user.IsDeleted || (proofUserId is not null && proofUserId != user.Id))
                throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);
            if (proofUserId is null)
            {
                proofUserId = user.Id;
                proofStamp = user.SecurityStamp;
            }
            await coordinator.TouchAsync(user, affectsAdminAvailability: true);
            if (proofStamp != user.SecurityStamp && await userManager.CheckPasswordAsync(user, request.Password))
                throw new AuthenticationException(StringConstants.InvalidUsernameOrPassword);

            var result = await signInManager.PasswordSignInAsync(
                request.UserName, request.Password, isPersistent: false, lockoutOnFailure: true);
            if ((!result.Succeeded && !result.IsLockedOut)
                || (result.IsLockedOut && !await userManager.CheckPasswordAsync(user, request.Password)))
                return new AccountWriteOutcome<AuthResponse>(null,
                    new AuthenticationException(StringConstants.InvalidUsernameOrPassword));

            var activeBan = await dbContext.UserBans.ActiveForUser(user.Id, DateTime.UtcNow)
                .OrderByDescending(ban => ban.BannedAt).FirstOrDefaultAsync();
            if (activeBan is not null)
                return new AccountWriteOutcome<AuthResponse>(null, new AuthenticationException(
                    activeBan.BannedUntil is null
                        ? StringConstants.BannedPermanently.Format(activeBan.Reason)
                        : StringConstants.BannedTemporarily.Format(activeBan.BannedUntil, activeBan.Reason)));
            if (result.IsLockedOut)
                return new AccountWriteOutcome<AuthResponse>(null,
                    new AuthenticationException(StringConstants.AccountLockedOut));
            return new AccountWriteOutcome<AuthResponse>(await GenerateAuthResponseAsync(user));
        });
    }

    /// <inheritdoc />
    public async Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request)
    {
        RequestValidationHelper.Validate(request);
        var tokenHash = HashToken(request.RefreshToken);
        return await coordinator.ExecuteAsync(async () =>
        {
            var storedToken = await dbContext.RefreshTokens.Include(token => token.User)
                .FirstOrDefaultAsync(token => token.Token == tokenHash);
            if (storedToken is null)
                throw new AuthenticationException(StringConstants.InvalidOrExpiredRefreshToken);
            await coordinator.TouchAsync(storedToken.User);
            await coordinator.EnsureEligibleAsync(storedToken.User);

            if (storedToken.IsRevoked && storedToken.RevokeReason == RevokeReason.Rotated)
            {
                await RefreshTokenOps.RevokeAllActiveAsync(dbContext, storedToken.UserId);
                return new AccountWriteOutcome<AuthResponse>(null,
                    new AuthenticationException(StringConstants.TokenReuseDetected));
            }
            if (!storedToken.IsActive)
                throw new AuthenticationException(StringConstants.InvalidOrExpiredRefreshToken);

            storedToken.RevokedAt = DateTime.UtcNow;
            storedToken.RevokeReason = RevokeReason.Rotated;
            await dbContext.SaveChangesAsync();
            var response = await GenerateAuthResponseAsync(storedToken.User);
            var staleTokens = await dbContext.RefreshTokens
                .Where(token => token.UserId == storedToken.UserId &&
                    (token.ExpiresAt <= DateTime.UtcNow ||
                     (token.RevokedAt != null && token.RevokeReason != RevokeReason.Rotated)))
                .ToListAsync();
            dbContext.RefreshTokens.RemoveRange(staleTokens);
            return new AccountWriteOutcome<AuthResponse>(response);
        });
    }

    /// <inheritdoc />
    public async Task RevokeRefreshTokenAsync(RefreshTokenRequest request)
    {
        RequestValidationHelper.Validate(request);
        var tokenHash = HashToken(request.RefreshToken);
        await coordinator.ExecuteAsync(async () =>
        {
            var user = await coordinator.GetActorAsync();
            var storedToken = await dbContext.RefreshTokens.FirstOrDefaultAsync(token => token.Token == tokenHash);
            if (storedToken is null || !storedToken.IsActive)
                throw new AuthenticationException(StringConstants.InvalidOrExpiredRefreshToken);
            if (storedToken.UserId != user.Id)
                throw new AuthorizationException(StringConstants.TokenDoesNotBelongToUser);
            storedToken.RevokedAt = DateTime.UtcNow;
            storedToken.RevokeReason = RevokeReason.UserRevoked;
        });
    }

    /// <inheritdoc />
    public async Task AssignRoleAsync(AssignRoleRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.UserName), nameof(request.UserName));
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeName(request.Role), nameof(request.Role));
        await coordinator.ExecuteAsync(async () =>
        {
            var actor = await coordinator.GetActorAsync();
            if (!await userManager.IsInRoleAsync(actor, AppRoles.Admin))
                throw new AuthorizationException(StringConstants.InsufficientPermissions);
            var user = await userManager.FindByNameAsync(request.UserName)
                ?? throw new NotFoundException(StringConstants.UserNotFound.Format(request.UserName));
            if (user.Id == actor.Id)
                throw new AuthorizationException(StringConstants.InsufficientPermissions);
            if (user.IsDeleted)
                throw new ConflictException(StringConstants.UserAlreadyDeleted);
            await coordinator.TouchAsync(user);
            if (request.Role == AppRoles.Admin)
                await coordinator.TouchAdminAvailabilityAsync();
            await dbContext.SaveChangesAsync();
            if (await userManager.IsInRoleAsync(user, request.Role))
                throw new ConflictException(StringConstants.UserAlreadyHasRole.Format(request.Role));
            AccountWriteCoordinator.EnsureSucceeded(await userManager.AddToRoleAsync(user, request.Role));
        });
    }

    /// <inheritdoc />
    public async Task ForgotPasswordAsync(ForgotPasswordRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeEmail(request.Email), nameof(request.Email));
        var token = await coordinator.ExecuteAsync(async () =>
        {
            var user = await userManager.FindByEmailAsync(request.Email);
            if (user is null)
                return new AccountWriteOutcome<string?>(null);
            await coordinator.TouchAsync(user);
            if (!await coordinator.IsRecoveryEligibleAsync(user))
                return new AccountWriteOutcome<string?>(null);
            return new AccountWriteOutcome<string?>(await userManager.GeneratePasswordResetTokenAsync(user));
        });
        if (token is not null)
            await notificationService.SendPasswordResetTokenAsync(request.Email, token);
    }

    /// <inheritdoc />
    public async Task ResetPasswordAsync(ResetPasswordRequest request)
    {
        RequestValidationHelper.Validate(request);
        RequestValidationHelper.ValidateNormalizedIdentity(() => userManager.NormalizeEmail(request.Email), nameof(request.Email));
        await coordinator.ExecuteAsync(async () =>
        {
            var user = await userManager.FindByEmailAsync(request.Email);
            if (user is null)
                throw new BusinessValidationException(StringConstants.PasswordResetFailed);
            await coordinator.TouchAsync(user, affectsAdminAvailability: true);
            if (!await coordinator.IsRecoveryEligibleAsync(user))
                throw new BusinessValidationException(StringConstants.PasswordResetFailed);
            var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(e => e.Code.StartsWith("Password", StringComparison.Ordinal)))
                    throw new PasswordValidationException(result.Errors.Select(e => e.Description));
                if (result.Errors.Any(e => e.Code == "ConcurrencyFailure"))
                    AccountWriteCoordinator.EnsureSucceeded(result);
                throw new BusinessValidationException(StringConstants.PasswordResetFailed);
            }
            await RefreshTokenOps.RevokeAllActiveAsync(dbContext, user.Id);
        });
    }

    /// <inheritdoc />
    public async Task ChangePasswordAsync(ChangePasswordRequest request)
    {
        RequestValidationHelper.Validate(request);
        await coordinator.ExecuteAsync(async () =>
        {
            var user = await coordinator.GetActorAsync();
            await coordinator.TouchAsync(user, affectsAdminAvailability: true);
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
                return new AccountWriteOutcome<bool>(false,
                    new AuthenticationException(StringConstants.AccountLockedOut));
            if (!signInResult.Succeeded)
                return new AccountWriteOutcome<bool>(false,
                    new AuthenticationException(StringConstants.IncorrectCurrentPassword));
            var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
                    AccountWriteCoordinator.EnsureSucceeded(result);
                throw new PasswordValidationException(result.Errors.Select(error => error.Description));
            }
            await RefreshTokenOps.RevokeAllActiveAsync(dbContext, user.Id);
            return new AccountWriteOutcome<bool>(true);
        });
    }

    private async Task<AuthResponse> GenerateAuthResponseAsync(AppUser user)
    {
        await dbContext.SaveChangesAsync();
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
