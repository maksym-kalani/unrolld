using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Business.Models.Users;
using Unrolld.Data;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class UsersService(
    AppDbContext dbContext,
    UserManager<User> userManager,
    IAuthContext authContext,
    IStoredFileService files,
    INotificationsService notifications,
    ICampaignService campaigns,
    ILogger<UsersService> logger,
    TimeProvider timeProvider) : IUsersService
{
    private static readonly SortMap<User> DirectorySortMap =
        new SortMap<User>(nameof(User.UserName), SortDirection.Asc, u => u.Id)
            .Add(nameof(User.UserName), u => u.UserName!)
            .Add(nameof(User.CreatedAt), u => u.CreatedAt);

    private static readonly SortMap<User> StaffSortMap =
        new SortMap<User>(nameof(User.UserName), SortDirection.Asc, u => u.Id)
            .Add(nameof(User.UserName), u => u.UserName!)
            .Add(nameof(User.Email), u => u.Email!)
            .Add(nameof(User.CreatedAt), u => u.CreatedAt);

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
        if (request.Id is { } userId)
            query = query.Where(u => u.Id == userId);
        if (PostgresLikePattern.ForLiteralSubstring(request.Search) is { } pattern)
            query = query.Where(u => EF.Functions.ILike(u.UserName!, pattern, PostgresLikePattern.EscapeCharacter));

        if (request.Following is not null || request.Followers is not null)
        {
            var actorId = authContext.GetUserIdOrThrow();
            if (request.Following is { } following)
                query = query.Where(user => dbContext.UserFollows.Any(follow => follow.FollowerId == actorId
                    && follow.FollowedId == user.Id) == following);
            if (request.Followers is { } followers)
                query = query.Where(user => dbContext.UserFollows.Any(follow => follow.FollowedId == actorId
                    && follow.FollowerId == user.Id) == followers);
        }

        return await query.ToPagedResponseAsync(request, DirectorySortMap,
            u => new UserDirectoryProjection
            {
                Id = u.Id,
                UserName = u.UserName ?? string.Empty,
                ProfilePictureId = u.ProfilePictureId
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
        if (request.Id is { } userId)
            query = query.Where(u => u.Id == userId);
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

        SortMap<User> map = request.IsDeleted == true && string.Equals(request.SortBy, nameof(User.Email), StringComparison.OrdinalIgnoreCase)
            ? new SortMap<User>(nameof(User.UserName), SortDirection.Asc, u => u.Id).Add(nameof(User.Email), _ => string.Empty)
            : StaffSortMap;
        var page = await query.ToPagedResponseAsync(request, map,
            u => new User
            {
                Id = u.Id,
                UserName = u.UserName,
                Email = u.Email,
                CreatedAt = u.CreatedAt,
                DeletedAt = u.DeletedAt,
                ProfilePictureId = u.ProfilePictureId,
                UserRoles = u.UserRoles,
                ProfileLinks = u.ProfileLinks
            }, ct);
        var userIds = page.Items.Select(u => u.Id).ToList();
        if (request.IsDeleted != true && userIds.Count > 0)
        {
            var links = await dbContext.UserProfileLinks.AsNoTracking().Where(link => userIds.Contains(link.UserId))
                .OrderBy(link => link.Position).ToListAsync(ct);
            foreach (var user in page.Items)
                user.ProfileLinks = links.Where(link => link.UserId == user.Id).ToList();
        }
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

    /// <inheritdoc />
    public async Task<UserProfileResponse?> GetProfileAsync(long id, CancellationToken ct = default)
    {
        if (!await authContext.IsAuthorizedAsync(AppPolicies.RequireUser))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        RequestValidationHelper.ValidateId(id);
        var viewerId = authContext.GetUserIdOrThrow();
        var now = DateTime.UtcNow;
        var profile = await dbContext.VisibleDirectoryUsers(now).AsNoTracking().AsSplitQuery()
            .Where(user => user.Id == id)
            .Select(user => new
            {
                User = new User
                {
                    Id = user.Id,
                    UserName = user.UserName,
                    CreatedAt = user.CreatedAt,
                    ProfilePictureId = user.ProfilePictureId,
                    UserRoles = user.UserRoles.Select(role => new AppUserRole
                    {
                        Role = new IdentityRole<long> { Name = role.Role.Name },
                    }).ToList(),
                    ProfileLinks = user.ProfileLinks,
                    FavoriteGames = user.FavoriteGames
                        .OrderByDescending(favorite => favorite.AddedAt).ThenBy(favorite => favorite.GameId)
                        .Select(favorite => new UserFavoriteGame
                        {
                            GameId = favorite.GameId,
                            Game = new Game { Name = favorite.Game.Name, LogoId = favorite.Game.LogoId },
                        }).ToList(),
                    WishlistGames = user.WishlistGames
                        .OrderByDescending(selection => selection.AddedAt).ThenBy(selection => selection.GameId)
                        .Select(selection => new UserWishlistGame
                        {
                            GameId = selection.GameId,
                            Game = new Game { Name = selection.Game.Name, LogoId = selection.Game.LogoId },
                        }).ToList(),
                },
                IsFollowing = dbContext.UserFollows.Any(follow => follow.FollowerId == viewerId
                    && follow.FollowedId == user.Id),
            }).SingleOrDefaultAsync(ct);
        return profile?.User.ToProfileResponse(profile.IsFollowing);
    }

    /// <inheritdoc />
    public async Task<UserProfileStatisticsResponse?> GetProfileStatisticsAsync(long id, CancellationToken ct = default)
    {
        if (!await authContext.IsAuthorizedAsync(AppPolicies.RequireUser))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        RequestValidationHelper.ValidateId(id);
        var visible = await dbContext.VisibleDirectoryUsers(DateTime.UtcNow).AnyAsync(user => user.Id == id, ct);
        return visible ? await campaigns.GetUserPlayStatisticsAsync(id, ct) : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<UserProfileLinkResponse>> ReplaceProfileLinksAsync(long id,
        ReplaceUserProfileLinksRequest request, CancellationToken ct = default)
    {
        if (!await authContext.IsAuthorizedAsync(AppPolicies.RequireUser))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        RequestValidationHelper.ValidateId(id);
        RequestValidationHelper.Validate(request);
        var actorId = authContext.GetUserIdOrThrow();
        var isOtherAccount = actorId != id;
        if (isOtherAccount && !await authContext.IsAuthorizedAsync(AppPolicies.RequireAdmin))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
            try
            {
                var actor = await dbContext.Users.Include(user => user.UserRoles).ThenInclude(role => role.Role)
                    .SingleOrDefaultAsync(user => user.Id == actorId, ct);
                var now = DateTime.UtcNow;
                if (actor is null || actor.DeletedAt is not null
                    || await dbContext.UserBans.Active(now).AnyAsync(ban => ban.UserId == actorId, ct))
                    throw new AuthorizationException(StringConstants.InsufficientPermissions);
                if (isOtherAccount && !actor.UserRoles.Any(role => role.Role.Name == "Admin"))
                    throw new AuthorizationException(StringConstants.InsufficientPermissions);

                var target = await dbContext.Users.SingleOrDefaultAsync(user => user.Id == id && user.DeletedAt == null, ct)
                    ?? throw new NotFoundException(StringConstants.AccountNotFound);
                target.ConcurrencyStamp = Guid.NewGuid().ToString();
                await dbContext.SaveChangesAsync(ct);
                var saved = await dbContext.UserProfileLinks.Where(link => link.UserId == id).ToListAsync(ct);
                dbContext.UserProfileLinks.RemoveRange(saved);
                await dbContext.SaveChangesAsync(ct);
                var links = request.Links ?? [];
                for (var position = 0; position < links.Count; position++)
                {
                    var item = links[position]!;
                    dbContext.UserProfileLinks.Add(new UserProfileLink
                    {
                        UserId = id,
                        Label = item.Label,
                        Url = item.Url,
                        Position = position
                    });
                }
                await dbContext.SaveChangesAsync(ct);
                var result = await dbContext.UserProfileLinks.AsNoTracking().Where(link => link.UserId == id)
                    .OrderBy(link => link.Position).Select(link => new UserProfileLinkResponse
                    {
                        Label = link.Label,
                        Url = link.Url
                    }).ToListAsync(ct);
                await transaction.CommitAsync(ct);
                return result;
            }
            catch (DbUpdateConcurrencyException) when (attempt < 2)
            {
                await transaction.RollbackAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException(StringConstants.AccountChangedConcurrently);
            }
        }
        throw new ConflictException(StringConstants.AccountChangedConcurrently);
    }

    /// <inheritdoc />
    public Task AddFavoriteGameAsync(AddUserFavoriteGameRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        return ChangeGameSelectionAsync(request.GameId!.Value, add: true, wishlist: false, ct);
    }

    /// <inheritdoc />
    public Task RemoveFavoriteGameAsync(long gameId, CancellationToken ct = default) =>
        ChangeGameSelectionAsync(gameId, add: false, wishlist: false, ct);

    /// <inheritdoc />
    public Task AddWishlistGameAsync(AddUserWishlistGameRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        return ChangeGameSelectionAsync(request.GameId!.Value, add: true, wishlist: true, ct);
    }

    /// <inheritdoc />
    public Task RemoveWishlistGameAsync(long gameId, CancellationToken ct = default) =>
        ChangeGameSelectionAsync(gameId, add: false, wishlist: true, ct);

    private async Task ChangeGameSelectionAsync(long gameId, bool add, bool wishlist, CancellationToken ct)
    {
        if (!await authContext.IsAuthorizedAsync(AppPolicies.RequireUser))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        var userId = authContext.GetUserIdOrThrow();
        var securityStamp = authContext.SecurityStamp
            ?? throw new AuthenticationException(StringConstants.AuthenticationRequired);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
            var owner = await UserEligibilityHelper.LoadAsync(dbContext, userId, securityStamp, DateTime.UtcNow, ct);

            try
            {
                await UserTrackingHelper.TrackForWriteAsync(dbContext, owner, ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync(ct);
                continue;
            }

            await GameTrackingHelper.TrackForWriteAsync(dbContext, gameId, ct);
            if (wishlist && add)
            {
                dbContext.UserWishlistGames.Add(new UserWishlistGame
                {
                    UserId = userId,
                    GameId = gameId,
                    AddedAt = DateTime.UtcNow,
                });
            }
            else if (wishlist)
            {
                var selection = await dbContext.UserWishlistGames.SingleOrDefaultAsync(
                    selection => selection.UserId == userId && selection.GameId == gameId, ct)
                    ?? throw new NotFoundException(StringConstants.WishlistGameNotFound);
                dbContext.UserWishlistGames.Remove(selection);
            }
            else if (add)
            {
                dbContext.UserFavoriteGames.Add(new UserFavoriteGame
                {
                    UserId = userId,
                    GameId = gameId,
                    AddedAt = DateTime.UtcNow,
                });
            }
            else
            {
                var favorite = await dbContext.UserFavoriteGames.SingleOrDefaultAsync(
                    favorite => favorite.UserId == userId && favorite.GameId == gameId, ct)
                    ?? throw new NotFoundException(StringConstants.FavoriteGameNotFound);
                dbContext.UserFavoriteGames.Remove(favorite);
            }

            await dbContext.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return;
        }

        throw new ConflictException(StringConstants.AccountChangedConcurrently);
    }

    /// <inheritdoc />
    public Task FollowAsync(FollowUserRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        return ChangeFollowAsync(request.UserId, add: true, ct);
    }

    /// <inheritdoc />
    public Task UnfollowAsync(long userId, CancellationToken ct = default)
    {
        RequestValidationHelper.ValidateId(userId);
        return ChangeFollowAsync(userId, add: false, ct);
    }

    private async Task ChangeFollowAsync(long targetId, bool add, CancellationToken ct)
    {
        if (!await authContext.IsAuthorizedAsync(AppPolicies.RequireUser))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        var actorId = authContext.GetUserIdOrThrow();
        if (add && actorId == targetId)
            throw new BusinessValidationException(StringConstants.CannotFollowSelf);
        var stamp = authContext.SecurityStamp ?? throw new AuthenticationException(StringConstants.AuthenticationRequired);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
            try
            {
                var now = DateTime.UtcNow;
                var actor = await UserEligibilityHelper.LoadAsync(dbContext, actorId, stamp, now, ct);
                var pair = dbContext.UserFollows.Where(follow => follow.FollowerId == actorId && follow.FollowedId == targetId);
                if (add)
                {
                    var target = await dbContext.VisibleDirectoryUsers(now).SingleOrDefaultAsync(user => user.Id == targetId, ct)
                        ?? throw new NotFoundException(StringConstants.AccountNotFound);
                    var actorFirst = actorId < targetId;
                    await UserTrackingHelper.TrackForWriteAsync(dbContext, actorFirst ? actor : target, ct);
                    await UserTrackingHelper.TrackForWriteAsync(dbContext, actorFirst ? target : actor, ct);
                    if (await pair.AnyAsync(ct))
                        throw new ConflictException(StringConstants.UserAlreadyFollowed);

                    await notifications.CreateAsync(new CreateNotificationRequest
                    {
                        RecipientId = targetId,
                        Title = StringConstants.NewFollowerTitle,
                        Description = StringConstants.NewFollowerDescription,
                        Kind = NotificationKind.NewFollower,
                        Context = new NotificationContext { ActorUserId = actorId },
                    }, transaction, ct);
                    dbContext.UserFollows.Add(new UserFollow { FollowerId = actorId, FollowedId = targetId });
                }
                else
                {
                    await UserTrackingHelper.TrackForWriteAsync(dbContext, actor, ct);
                    var follow = await pair.SingleOrDefaultAsync(ct)
                        ?? throw new NotFoundException(StringConstants.UserFollowNotFound);
                    dbContext.UserFollows.Remove(follow);
                }

                await dbContext.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return;
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync(ct);
            }
        }

        throw new ConflictException(StringConstants.AccountChangedConcurrently);
    }

    private static bool IsProtectedSort(string? sortBy) =>
        string.Equals(sortBy, nameof(User.Email), StringComparison.OrdinalIgnoreCase)
        || string.Equals(sortBy, "Role", StringComparison.OrdinalIgnoreCase)
        || string.Equals(sortBy, "Roles", StringComparison.OrdinalIgnoreCase)
        || string.Equals(sortBy, "IsBanned", StringComparison.OrdinalIgnoreCase)
        || string.Equals(sortBy, "IsDeleted", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task<(StoredFilePictureResponse Picture, bool Created)> SetProfilePictureAsync(string fileName,
        string mediaType, Stream content, CancellationToken ct = default)
    {
        var userId = authContext.GetUserIdOrThrow();
        var staged = await files.StageAsync(StoredFileKind.Picture, StoredFileLimits.ProfilePictureBytes,
            fileName, mediaType, content, ct);
        IDbContextTransaction? transaction = null;
        var commitAttempted = false;
        try
        {
            transaction = await dbContext.Database.BeginTransactionAsync(ct);
            var user = await UserTrackingHelper.TrackForWriteAsync(dbContext, userId, ct);
            var previous = await RetireProfilePictureAsync(user, ct);
            var picture = staged.ToEntity(StoredFileKind.Picture, userId);
            dbContext.StoredFiles.Add(picture);
            await dbContext.SaveChangesAsync(ct);
            user.ProfilePictureId = picture.Id;
            await dbContext.SaveChangesAsync(ct);
            commitAttempted = true;
            await transaction.CommitAsync(ct);
            if (previous is not null)
                files.CleanUpBlob(previous.BlobKey, previous.Id);
            return (new StoredFilePictureResponse { Id = picture.Id }, previous is null);
        }
        catch (Exception ex)
        {
            await StoredFileWriteHelper.CleanUpFailedWriteAsync(files, logger, staged.BlobKey,
                transaction, commitAttempted, ex);
            if (StoredFileWriteHelper.IsSerializationFailure(ex))
                throw new ConflictException(StringConstants.StoredFileChangedConcurrently);
            throw;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
    }

    /// <inheritdoc />
    public async Task RemoveProfilePictureAsync(CancellationToken ct = default)
    {
        var userId = authContext.GetUserIdOrThrow();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        var user = await UserTrackingHelper.TrackForWriteAsync(dbContext, userId, ct);
        var picture = await RetireProfilePictureAsync(user, ct)
            ?? throw new NotFoundException(StringConstants.StoredFileNotFound);
        await dbContext.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        files.CleanUpBlob(picture.BlobKey, picture.Id);
    }

    private async Task<StoredFile?> RetireProfilePictureAsync(User user, CancellationToken ct)
    {
        if (user.ProfilePictureId is not { } pictureId)
            return null;
        var picture = await dbContext.StoredFiles.SingleAsync(file => file.Id == pictureId
            && file.Kind == StoredFileKind.Picture, ct);
        user.ProfilePictureId = null;
        dbContext.StoredFiles.Remove(picture);
        return picture;
    }

    /// <inheritdoc />
    public Task DeleteAsync(long id, CancellationToken ct = default)
    {
        RequestValidationHelper.ValidateId(id);
        return DeleteAccountAsync(id, ct);
    }

    /// <inheritdoc />
    public Task DeleteSelfAsync(CancellationToken ct = default) => DeleteAccountAsync(null, ct);

    private async Task DeleteAccountAsync(long? targetId, CancellationToken ct)
    {
        var actorId = authContext.GetUserIdOrThrow();
        if (targetId == actorId)
            throw new AuthorizationException(StringConstants.InsufficientPermissions);

        var actor = await userManager.FindByIdAsync(actorId.ToString(CultureInfo.InvariantCulture))
            ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);
        if (actor.IsDeleted || await dbContext.UserBans.ActiveForUser(actorId, timeProvider.GetUtcNow().UtcDateTime)
                .AnyAsync(ct))
            throw new AuthenticationException(StringConstants.AuthenticationRequired);

        var user = actor;
        if (targetId is { } id)
        {
            if (!await userManager.IsInRoleAsync(actor, AppRoles.Admin))
                throw new AuthorizationException(StringConstants.InsufficientPermissions);

            user = await userManager.FindByIdAsync(id.ToString(CultureInfo.InvariantCulture))
                ?? throw new NotFoundException(StringConstants.UserNotFound.Format(id));
        }

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Contains(AppRoles.Admin))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        if (user.IsDeleted)
            throw new ConflictException(StringConstants.UserAlreadyDeleted);
        if (!roles.Contains(AppRoles.User) && !roles.Contains(AppRoles.Moderator))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);

        logger.LogDebug("Deleting user {UserId}", user.Id);
        try
        {
            await DeleteUserAsync(user, roles, actorId, ct);
        }
        catch (Exception ex) when (ex.IsPostgresDeadlock())
        {
            throw new ConflictException(StringConstants.AccountChangedConcurrently);
        }
        logger.LogDebug("Deleted user {UserId}", user.Id);
    }

    private async Task DeleteUserAsync(User user, IList<string> roles, long actorId, CancellationToken ct)
    {
        var replacement = "deleted-user-" + RandomNumberGenerator.GetString("abcdefghijklmnopqrstuvwxyz0123456789", 8);
        if (user.NormalizedUserName is { } formerName
            && string.Equals(formerName, userManager.NormalizeName(replacement), StringComparison.Ordinal))
            throw new ConflictException(StringConstants.UsernameAlreadyInUse);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        EnsureDeletionSucceeded(await userManager.RemoveFromRolesAsync(user, roles));
        EnsureDeletionSucceeded(await userManager.RemovePasswordAsync(user));
        EnsureDeletionSucceeded(await userManager.SetUserNameAsync(user, replacement));
        EnsureDeletionSucceeded(await userManager.SetLockoutEnabledAsync(user, true));
        EnsureDeletionSucceeded(await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue));
        EnsureDeletionSucceeded(await userManager.UpdateSecurityStampAsync(user));

        user.Email = null;
        user.NormalizedEmail = null;
        user.EmailConfirmed = false;
        user.PhoneNumber = null;
        user.PhoneNumberConfirmed = false;
        user.TwoFactorEnabled = false;
        user.AccessFailedCount = 0;
        var deletionTime = timeProvider.GetUtcNow();
        user.DeletedAt = deletionTime.UtcDateTime;
        await dbContext.SaveChangesAsync(ct);

        await dbContext.UserClaims.Where(claim => claim.UserId == user.Id).ExecuteDeleteAsync(ct);
        await dbContext.UserLogins.Where(login => login.UserId == user.Id).ExecuteDeleteAsync(ct);
        await dbContext.UserTokens.Where(token => token.UserId == user.Id).ExecuteDeleteAsync(ct);
        await dbContext.UserProfileLinks.Where(link => link.UserId == user.Id).ExecuteDeleteAsync(ct);
        await dbContext.Notifications.Where(item => item.RecipientId == user.Id).ExecuteDeleteAsync(ct);
        await dbContext.UserRecaps.Where(recap => recap.UserId == user.Id).ExecuteDeleteAsync(ct);
        await dbContext.PendingEmails.Where(item => item.RecipientId == user.Id).ExecuteDeleteAsync(ct);
        await dbContext.CampaignInvitations.Where(invitation => invitation.Decision == null
                && (invitation.SenderUserId == user.Id || invitation.RecipientUserId == user.Id))
            .ExecuteDeleteAsync(ct);
        await dbContext.UserFollows.Where(follow => follow.FollowerId == user.Id || follow.FollowedId == user.Id)
            .ExecuteDeleteAsync(ct);
        await dbContext.UserFavoriteGames.IgnoreQueryFilters([QueryFilterNames.SoftDelete])
            .Where(favorite => favorite.UserId == user.Id).ExecuteDeleteAsync(ct);
        await dbContext.UserWishlistGames.IgnoreQueryFilters([QueryFilterNames.SoftDelete])
            .Where(selection => selection.UserId == user.Id).ExecuteDeleteAsync(ct);
        await RefreshTokenHelper.RevokeAllActiveAsync(dbContext, user.Id, ct);
        var picture = await RetireProfilePictureAsync(user, ct);
        await dbContext.SaveChangesAsync(ct);
        await campaigns.EndParticipationForDeletedUserAsync(user.Id, actorId, deletionTime, transaction, ct);

        await transaction.CommitAsync(ct);
        if (picture is { } retired)
            files.CleanUpBlob(retired.BlobKey, retired.Id);
    }

    private static void EnsureDeletionSucceeded(IdentityResult result)
    {
        if (result.Succeeded)
            return;
        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
            throw new ConflictException(StringConstants.AccountChangedConcurrently);
        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.DuplicateUserName)))
            throw new ConflictException(StringConstants.UsernameAlreadyInUse);

        throw new InvalidOperationException($"Account deletion Identity operation failed: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
    }
}
