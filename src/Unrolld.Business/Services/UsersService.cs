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
    ILogger<UsersService> logger,
    IAccountWriteCoordinator coordinator) : IUsersService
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

        await coordinator.ExecuteAsync(async () =>
        {
            var actor = await coordinator.GetActorAsync(ct);
            if (!await userManager.IsInRoleAsync(actor, AppRoles.Admin))
                throw new AuthorizationException(StringConstants.InsufficientPermissions);
            var user = await userManager.FindByIdAsync(id)
                ?? throw new NotFoundException(StringConstants.UserNotFound.Format(id));
            await coordinator.TouchAsync(user, affectsAdminAvailability: true, ct);
            if (user.IsDeleted)
                throw new ConflictException(StringConstants.UserAlreadyDeleted);
            if (await userManager.IsInRoleAsync(user, AppRoles.Admin))
                throw new AuthorizationException(StringConstants.InsufficientPermissions);
            await RemoveAccountAsync(user, ct);
        }, ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Deleted user {UserId}", id);
    }

    /// <inheritdoc />
    public Task DeleteSelfAsync(CancellationToken ct = default) => coordinator.ExecuteAsync(async () =>
    {
        var actor = await coordinator.GetActorAsync(ct);
        var roles = await userManager.GetRolesAsync(actor);
        if (!roles.Any(role => role is AppRoles.User or AppRoles.Moderator or AppRoles.Admin))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        await coordinator.TouchAsync(actor, affectsAdminAvailability: true, ct);
        if (roles.Contains(AppRoles.Admin) && !await HasAnotherWorkingAdminAsync(actor.Id, ct))
            throw new ConflictException(StringConstants.LastWorkingAdmin);
        await RemoveAccountAsync(actor, ct);
    }, ct);

    private async Task<bool> HasAnotherWorkingAdminAsync(string actorId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var evaluationTime = now.UtcDateTime;
        var candidates = await dbContext.Users.AsNoTracking().Where(user => user.Id != actorId
            && user.DeletedAt == null && user.PasswordHash != null && user.PasswordHash != ""
            && user.UserName != null && user.UserName != "" && user.Email != null
            && (!user.LockoutEnabled || user.LockoutEnd == null || user.LockoutEnd <= now)
            && user.UserRoles.Any(link => link.Role.Name == AppRoles.Admin)
            && !dbContext.UserBans.Active(evaluationTime).Any(ban => ban.UserId == user.Id)).ToListAsync(ct);
        foreach (var candidate in candidates)
        {
            if (!candidate.TwoFactorEnabled || (await userManager.GetValidTwoFactorProvidersAsync(candidate)).Count == 0)
                return true;
        }
        return false;
    }

    private async Task RemoveAccountAsync(AppUser user, CancellationToken ct)
    {
        var bans = await dbContext.UserBans.Where(ban => ban.UserId == user.Id
            || ban.BannedByUserId == user.Id || ban.UnbannedByUserId == user.Id).ToListAsync(ct);
        foreach (var ban in bans)
        {
            if (ban.UserId == user.Id)
                ban.UserId = null;
            if (ban.BannedByUserId == user.Id)
                ban.BannedByUserId = null;
            if (ban.UnbannedByUserId == user.Id)
                ban.UnbannedByUserId = null;
        }
        var tokens = await dbContext.RefreshTokens.Where(token => token.UserId == user.Id).ToListAsync(ct);
        dbContext.RefreshTokens.RemoveRange(tokens);
        AccountWriteCoordinator.EnsureSucceeded(await userManager.DeleteAsync(user));
    }
}
