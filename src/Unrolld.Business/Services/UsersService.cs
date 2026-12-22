using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class UsersService(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    IAuthContext authContext,
    ILogger<UsersService> logger) : IUsersService
{
    private static readonly SortMap<AppUser> SortMap =
        new SortMap<AppUser>(nameof(AppUser.UserName), SortDirection.Asc, u => u.Id)
            .Add(nameof(AppUser.UserName), u => u.UserName!)
            .Add(nameof(AppUser.Email), u => u.Email!)
            .Add(nameof(AppUser.CreatedAt), u => u.CreatedAt);

    /// <inheritdoc />
    public async Task<PagedResponse<UserResponse>> QueryAsync(UserQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        logger.LogDebug("Querying users");
        var now = DateTime.UtcNow;
        IQueryable<AppUser> query = dbContext.Users
            .AsNoTracking()
            .Include(u => u.UserRoles)
            .ThenInclude(ur => ur.Role);

        if (PostgresLikePattern.ForLiteralSubstring(request.Search) is { } pattern)
            query = query.Where(u => EF.Functions.ILike(u.UserName!, pattern, PostgresLikePattern.EscapeCharacter)
                || EF.Functions.ILike(u.Email!, pattern, PostgresLikePattern.EscapeCharacter));

        if (!string.IsNullOrWhiteSpace(request.Role))
            query = query.Where(u => u.UserRoles.Any(ur => ur.Role.Name == request.Role));

        if (request.IsBanned is { } isBanned)
            query = query.Where(u => dbContext.UserBans.Active(now).Any(b => b.UserId == u.Id) == isBanned);

        query = request.IsDeleted is { } isDeleted
            ? query.Where(u => u.DeletedAt != null == isDeleted)
            : query.Where(u => u.DeletedAt == null);

        var page = await query.ToPagedResponseAsync(request, SortMap, u => u, ct);
        var userIds = page.Items.Select(u => u.Id).ToList();

        var bannedUserIds = request.IsBanned switch
        {
            true => userIds.ToHashSet(),
            false => [],
            null => (await dbContext.UserBans
                    .Active(now)
                    .Where(b => b.UserId != null && userIds.Contains(b.UserId))
                    .Select(b => b.UserId!)
                    .Distinct()
                    .ToListAsync(ct))
                .ToHashSet(),
        };

        var result = new PagedResponse<UserResponse>
        {
            Items = page.Items
                .Select(u => u.ToResponse(bannedUserIds.Contains(u.Id)))
                .ToList(),
            Page = page.Page,
            PageSize = page.PageSize,
            TotalCount = page.TotalCount,
        };

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieved {Count} of {Total} users", result.Items.Count, result.TotalCount);
        return result;
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string id, CancellationToken ct = default)
    {
        RequestValidationHelper.ValidateId(id);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Deleting user {UserId}", id);
        var actingUserId = authContext.GetUserIdOrThrow();

        if (id == actingUserId)
            throw new AuthorizationException(StringConstants.InsufficientPermissions);

        await using (var transaction = await dbContext.Database.BeginTransactionAsync(ct))
        {
            var actor = await authContext.GetActorAsync(userManager, dbContext, ct);
            if (!await userManager.IsInRoleAsync(actor, AppRoles.Admin))
                throw new AuthorizationException(StringConstants.InsufficientPermissions);
            var user = await userManager.FindByIdAsync(id)
                ?? throw new NotFoundException(StringConstants.UserNotFound.Format(id));
            if (user.IsDeleted)
                throw new ConflictException(StringConstants.UserAlreadyDeleted);
            if (await userManager.IsInRoleAsync(user, AppRoles.Admin))
                throw new AuthorizationException(StringConstants.InsufficientPermissions);
            await RemoveAccountAsync(user, ct);
            await transaction.CommitAsync(ct);
        }
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Deleted user {UserId}", id);
    }

    /// <inheritdoc />
    public async Task DeleteSelfAsync(CancellationToken ct = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        var actor = await authContext.GetActorAsync(userManager, dbContext, ct);
        var roles = await userManager.GetRolesAsync(actor);
        if (roles.Contains(AppRoles.Admin) || !roles.Any(role => role is AppRoles.User or AppRoles.Moderator))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        await RemoveAccountAsync(actor, ct);
        await transaction.CommitAsync(ct);
    }

    private async Task RemoveAccountAsync(AppUser user, CancellationToken ct)
    {
        string? replacement = null;
        for (int candidate = 0; candidate < 3; candidate++)
        {
            string name = "deleted-user-" + RandomNumberGenerator.GetString("abcdefghijklmnopqrstuvwxyz0123456789", 8);
            if (userManager.NormalizeName(name) != user.NormalizedUserName
                && await userManager.FindByNameAsync(name) is null)
            {
                replacement = name;
                break;
            }
        }
        if (replacement is null)
            throw new ConflictException(StringConstants.UsernameAlreadyInUse);

        (await userManager.SetUserNameAsync(user, replacement)).EnsureSucceeded();
        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count > 0)
            (await userManager.RemoveFromRolesAsync(user, roles)).EnsureSucceeded();
        var claims = await userManager.GetClaimsAsync(user);
        if (claims.Count > 0)
            (await userManager.RemoveClaimsAsync(user, claims)).EnsureSucceeded();
        foreach (var login in await userManager.GetLoginsAsync(user))
            (await userManager.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey)).EnsureSucceeded();
        (await userManager.RemovePasswordAsync(user)).EnsureSucceeded();
        (await userManager.UpdateSecurityStampAsync(user)).EnsureSucceeded();

        dbContext.UserTokens.RemoveRange(await dbContext.UserTokens.Where(token => token.UserId == user.Id).ToListAsync(ct));
        dbContext.RefreshTokens.RemoveRange(await dbContext.RefreshTokens.Where(token => token.UserId == user.Id).ToListAsync(ct));
        user.Email = null;
        user.NormalizedEmail = null;
        user.EmailConfirmed = false;
        user.PhoneNumber = null;
        user.PhoneNumberConfirmed = false;
        user.PasswordHash = null;
        user.TwoFactorEnabled = false;
        user.LockoutEnabled = false;
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        user.CreatedAt = DateTime.UnixEpoch;
        user.DeletedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct);
    }
}
