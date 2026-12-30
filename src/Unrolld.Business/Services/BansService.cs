using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Data;
using Unrolld.Data.Entities;
using AuthorizationException = Unrolld.Business.Exceptions.AuthorizationException;

namespace Unrolld.Business.Services;

public class BansService(
    UserManager<User> userManager,
    AppDbContext dbContext,
    ILogger<BansService> logger,
    IAuthContext authContext,
    TimeProvider timeProvider) : IBansService
{
    private static readonly SortMap<UserBan> SortMap =
        new SortMap<UserBan>(nameof(UserBan.BannedAt), SortDirection.Desc, b => b.Id)
            .Add(nameof(UserBan.BannedAt), b => b.BannedAt)
            .Add(nameof(UserBan.BannedUntil), b => b.BannedUntil!);

    /// <inheritdoc />
    public async Task BanUserAsync(BanUserRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Banning user {UserId}", request.UserId);
        var actingUserId = authContext.GetUserIdOrThrow();

        if (request.UserId == actingUserId)
            throw new BusinessValidationException(StringConstants.CannotBanSelf);

        var now = DateTime.UtcNow;
        DateTime? bannedUntil = request.BannedUntil switch
        {
            { Kind: DateTimeKind.Local } until => until.ToUniversalTime(),
            { Kind: DateTimeKind.Unspecified } until => DateTime.SpecifyKind(until, DateTimeKind.Utc),
            _ => request.BannedUntil,
        };
        if (bannedUntil is not null && bannedUntil <= now)
            throw new BusinessValidationException(StringConstants.BannedUntilMustBeFuture);

        var actor = await GetUserAsync(actingUserId);
        var target = await userManager.FindByIdAsync(request.UserId.ToString(CultureInfo.InvariantCulture))
            ?? throw new NotFoundException(StringConstants.UserNotFound.Format(request.UserId));

        await EnsureCanActOnAsync(actor, target);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        var activeBan = await dbContext.UserBans
            .ActiveForUser(target.Id, now)
            .OrderByDescending(b => b.BannedAt)
            .FirstOrDefaultAsync(ct);

        if (activeBan is not null)
        {
            activeBan.UnbannedAt = now;
            activeBan.UnbannedByUserId = actor.Id;
            activeBan.UnbanReason = StringConstants.SupersededByNewBan;
        }

        dbContext.UserBans.Add(new UserBan
        {
            UserId = target.Id,
            BannedAt = now,
            BannedUntil = bannedUntil,
            Reason = request.Reason,
            BannedByUserId = actor.Id,
        });

        await EnsureSucceededAsync(await userManager.SetLockoutEnabledAsync(target, true));
        await EnsureSucceededAsync(await userManager.SetLockoutEndDateAsync(
            target, bannedUntil is null
                ? DateTimeOffset.MaxValue
                : new DateTimeOffset(bannedUntil.Value)));
        await EnsureSucceededAsync(await userManager.UpdateSecurityStampAsync(target));
        await RefreshTokenHelper.RevokeAllActiveAsync(dbContext, target.Id, ct);
        await dbContext.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Banned user {UserId}", request.UserId);
    }

    /// <inheritdoc />
    public async Task UnbanUserAsync(UnbanUserRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Unbanning user {UserId}", request.UserId);
        var actingUserId = authContext.GetUserIdOrThrow();
        var actor = await GetUserAsync(actingUserId);
        var target = await userManager.FindByIdAsync(request.UserId.ToString(CultureInfo.InvariantCulture))
            ?? throw new NotFoundException(StringConstants.UserNotFound.Format(request.UserId));

        await EnsureCanActOnAsync(actor, target);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        var now = DateTime.UtcNow;
        var activeBan = await dbContext.UserBans
            .ActiveForUser(target.Id, now)
            .OrderByDescending(b => b.BannedAt)
            .FirstOrDefaultAsync(ct)
            ?? throw new BusinessValidationException(StringConstants.UserNotCurrentlyBanned);

        activeBan.UnbannedAt = now;
        activeBan.UnbannedByUserId = actor.Id;
        activeBan.UnbanReason = request.UnbanReason;

        await EnsureSucceededAsync(await userManager.SetLockoutEndDateAsync(target, null));
        await EnsureSucceededAsync(await userManager.ResetAccessFailedCountAsync(target));
        await dbContext.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Unbanned user {UserId}", request.UserId);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<UserBanResponse>> QueryAsync(BanQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        logger.LogDebug("Querying user bans");
        var now = timeProvider.GetUtcNow().UtcDateTime;
        IQueryable<UserBan> query = dbContext.UserBans
            .Include(b => b.User)
            .Include(b => b.BannedByUser)
            .Include(b => b.UnbannedByUser);

        if (request.UserId is not null)
            query = query.Where(b => b.UserId == request.UserId);

        if (request.BannedByUserId is not null)
            query = query.Where(b => b.BannedByUserId == request.BannedByUserId);

        if (request.ActiveOnly)
            query = query.Active(now);

        var result = await query.ToPagedResponseAsync(request, SortMap, b => b.ToResponse(now), ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieved {Count} of {Total} user bans", result.Items.Count, result.TotalCount);
        return result;
    }

    private async Task<User> GetUserAsync(long userId) =>
        await userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture))
        ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);

    private async Task EnsureCanActOnAsync(User actor, User target)
    {
        var actorRoles = await userManager.GetRolesAsync(actor);
        var targetRoles = await userManager.GetRolesAsync(target);

        if (AppRoles.RankOf(targetRoles) >= AppRoles.RankOf(actorRoles))
            throw new AuthorizationException(StringConstants.InsufficientPrivilegeToBan);
        if (target.IsDeleted)
            throw new ConflictException(StringConstants.UserAlreadyDeleted);
    }

    private static Task EnsureSucceededAsync(IdentityResult result)
    {
        if (result.Succeeded)
            return Task.CompletedTask;

        throw new BusinessValidationException(string.Join(", ", result.Errors.Select(e => e.Description)));
    }
}
