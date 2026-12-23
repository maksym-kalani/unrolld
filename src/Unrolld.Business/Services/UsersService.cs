using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Business.Models.Users;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class UsersService(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    IAuthContext authContext,
    IStoredFileService files,
    ILogger<UsersService> logger) : IUsersService
{
    private static readonly SortMap<AppUser> DirectorySortMap =
        new SortMap<AppUser>(nameof(AppUser.UserName), SortDirection.Asc, u => u.Id)
            .Add(nameof(AppUser.UserName), u => u.UserName!)
            .Add(nameof(AppUser.CreatedAt), u => u.CreatedAt);

    private static readonly SortMap<AppUser> StaffSortMap =
        new SortMap<AppUser>(nameof(AppUser.UserName), SortDirection.Asc, u => u.Id)
            .Add(nameof(AppUser.UserName), u => u.UserName!)
            .Add(nameof(AppUser.Email), u => u.Email!)
            .Add(nameof(AppUser.CreatedAt), u => u.CreatedAt);

    /// <inheritdoc />
    public async Task<PagedResponse<UserResponse>> QueryAsync(UserQueryRequest request, CancellationToken ct = default)
    {
        if (!await authContext.IsAuthorizedAsync(AppPolicies.RequireUser))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        if (IsProtectedSort(request.SortBy))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        RequestValidationHelper.Validate(request);
        if (request.Id is { } id)
            RequestValidationHelper.ValidateId(id);

        var now = DateTime.UtcNow;
        var query = dbContext.VisibleDirectoryUsers(now).AsNoTracking();
        if (request.Id is { } accountId)
            query = query.Where(u => u.Id == accountId);
        if (PostgresLikePattern.ForLiteralSubstring(request.Search) is { } pattern)
            query = query.Where(u => EF.Functions.ILike(u.UserName!, pattern, PostgresLikePattern.EscapeCharacter));

        return await query.ToPagedResponseAsync(request, DirectorySortMap,
            u => new UserDirectoryProjection
            {
                Id = u.Id,
                UserName = u.UserName ?? string.Empty,
                CreatedAt = u.CreatedAt,
                ProfilePictureId = u.ProfilePictureId,
                Roles = u.UserRoles.Select(ur => ur.Role.Name!).ToList()
            },
            projection => projection.ToDirectoryResponse(), ct);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<StaffUserResponse>> QueryStaffAsync(StaffUserQueryRequest request, CancellationToken ct = default)
    {
        if (!await authContext.IsAuthorizedAsync(AppPolicies.RequireModerator))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        RequestValidationHelper.Validate(request);
        if (request.Id is { } id)
            RequestValidationHelper.ValidateId(id);

        var now = DateTime.UtcNow;
        var query = dbContext.Users.AsNoTracking()
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role).AsQueryable();
        if (request.Id is { } accountId)
            query = query.Where(u => u.Id == accountId);
        if (PostgresLikePattern.ForLiteralSubstring(request.Search) is { } pattern)
            query = query.Where(u => (u.DeletedAt == null && EF.Functions.ILike(u.Email!, pattern, PostgresLikePattern.EscapeCharacter))
                || EF.Functions.ILike(u.UserName!, pattern, PostgresLikePattern.EscapeCharacter));
        if (!string.IsNullOrWhiteSpace(request.Role))
            query = query.Where(u => u.DeletedAt == null && u.UserRoles.Any(ur => ur.Role.Name == request.Role));
        if (request.IsBanned is { } isBanned)
            query = query.Where(u => dbContext.UserBans.Active(now).Any(b => b.UserId == u.Id) == isBanned);
        query = request.IsDeleted == true
            ? query.Where(u => u.DeletedAt != null)
            : query.Where(u => u.DeletedAt == null);

        SortMap<AppUser> map = request.IsDeleted == true && string.Equals(request.SortBy, nameof(AppUser.Email), StringComparison.OrdinalIgnoreCase)
            ? new SortMap<AppUser>(nameof(AppUser.UserName), SortDirection.Asc, u => u.Id).Add(nameof(AppUser.Email), _ => string.Empty)
            : StaffSortMap;
        var page = await query.ToPagedResponseAsync(request, map, u => u, ct);
        var userIds = page.Items.Select(u => u.Id).ToList();
        var bannedUserIds = request.IsBanned switch
        {
            true => userIds.ToHashSet(),
            false => [],
            null => userIds.Count == 0 ? [] : (await dbContext.UserBans.Active(now)
                .Where(b => userIds.Contains(b.UserId)).Select(b => b.UserId).Distinct().ToListAsync(ct)).ToHashSet(),
        };
        return new PagedResponse<StaffUserResponse>
        {
            Items = page.Items.Select(u => u.ToStaffResponse(bannedUserIds.Contains(u.Id))).ToList(),
            Page = page.Page,
            PageSize = page.PageSize,
            TotalCount = page.TotalCount,
        };
    }

    private static bool IsProtectedSort(string? sortBy) =>
        string.Equals(sortBy, nameof(AppUser.Email), StringComparison.OrdinalIgnoreCase)
        || string.Equals(sortBy, "Role", StringComparison.OrdinalIgnoreCase)
        || string.Equals(sortBy, "Roles", StringComparison.OrdinalIgnoreCase)
        || string.Equals(sortBy, "IsBanned", StringComparison.OrdinalIgnoreCase)
        || string.Equals(sortBy, "IsDeleted", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public Task<(StoredFilePictureResponse Picture, bool Created)> SetProfilePictureAsync(string fileName,
        string mediaType, Stream content, CancellationToken ct = default)
    {
        var accountId = authContext.GetUserIdOrThrow();
        return files.SavePictureAsync(token => LockProfilePictureAsync(accountId, token), accountId,
            StoredFileLimits.ProfilePictureBytes, fileName, mediaType, content, ct);
    }

    /// <inheritdoc />
    public Task RemoveProfilePictureAsync(CancellationToken ct = default)
    {
        var accountId = authContext.GetUserIdOrThrow();
        return files.DeletePictureAsync(token => LockProfilePictureAsync(accountId, token), ct);
    }

    private async Task<PropertyEntry> LockProfilePictureAsync(string accountId, CancellationToken ct)
    {
        var account = await dbContext.Users.SingleOrDefaultAsync(x => x.Id == accountId && x.DeletedAt == null, ct)
            ?? throw new NotFoundException(StringConstants.AccountNotFound);
        account.ConcurrencyStamp = Guid.NewGuid().ToString();
        await dbContext.SaveChangesAsync(ct);
        return dbContext.Entry(account).Property(x => x.ProfilePictureId);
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
        var picture = user.ProfilePictureId is null ? null
            : await files.RetirePictureAsync(dbContext.Entry(user).Property(x => x.ProfilePictureId), ct);
        if (picture is not null)
            await dbContext.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);
        if (picture is { } retired)
            files.CleanUpBlob(retired.BlobKey, retired.FileId);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Deleted user {UserId}", id);
    }

    private static Task EnsureSucceededAsync(IdentityResult result)
    {
        if (result.Succeeded)
            return Task.CompletedTask;

        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
            throw new ConflictException(StringConstants.AccountChangedConcurrently);

        throw new BusinessValidationException(string.Join(", ", result.Errors.Select(e => e.Description)));
    }
}
