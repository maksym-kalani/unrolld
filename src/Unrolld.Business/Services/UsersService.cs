using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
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

        if (request.Id is { } id)
        {
            RequestValidationHelper.ValidateId(id);
            query = query.Where(u => u.Id == id);
        }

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
                    .Where(b => userIds.Contains(b.UserId))
                    .Select(b => b.UserId)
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
            throw new BusinessValidationException(StringConstants.CannotDeleteSelf);

        var user = await userManager.FindByIdAsync(id)
            ?? throw new NotFoundException(StringConstants.UserNotFound.Format(id));

        if (user.DeletedAt is not null)
            throw new ConflictException(StringConstants.UserAlreadyDeleted);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count > 0)
            await EnsureSucceededAsync(await userManager.RemoveFromRolesAsync(user, roles));

        await EnsureSucceededAsync(await userManager.RemovePasswordAsync(user));
        await EnsureSucceededAsync(await userManager.SetUserNameAsync(user, $"deleted-user-{user.Id}"));
        await EnsureSucceededAsync(await userManager.SetEmailAsync(user, $"deleted-{user.Id}@deleted.invalid"));
        await EnsureSucceededAsync(await userManager.SetLockoutEnabledAsync(user, true));
        await EnsureSucceededAsync(await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue));

        user.PhoneNumber = null;
        user.PhoneNumberConfirmed = false;
        user.TwoFactorEnabled = false;
        user.DeletedAt = DateTime.UtcNow;
        await EnsureSucceededAsync(await userManager.UpdateAsync(user));

        await RefreshTokenOps.RevokeAllActiveAsync(dbContext, user.Id, ct);

        await transaction.CommitAsync(ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Deleted user {UserId}", id);
    }

    private static Task EnsureSucceededAsync(IdentityResult result)
    {
        if (result.Succeeded)
            return Task.CompletedTask;

        throw new BusinessValidationException(string.Join(", ", result.Errors.Select(e => e.Description)));
    }
}
