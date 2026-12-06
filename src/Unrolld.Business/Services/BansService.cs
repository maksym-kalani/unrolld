using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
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
    UserManager<AppUser> userManager,
    AppDbContext dbContext,
    ILogger<BansService> logger,
    IAuthContext authContext,
    IAccountWriteCoordinator coordinator) : IBansService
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
        if (request.BannedUntil <= DateTime.UtcNow)
            throw new BusinessValidationException(StringConstants.BannedUntilMustBeFuture);

        await coordinator.ExecuteAsync(async () =>
        {
            var actor = await coordinator.GetActorAsync(ct);
            var target = await userManager.FindByIdAsync(request.UserId)
                ?? throw new NotFoundException(StringConstants.UserNotFound.Format(request.UserId));
            await coordinator.TouchAsync(target, affectsAdminAvailability: true, ct);
            await EnsureCanActOnAsync(actor, target);
            await dbContext.SaveChangesAsync(ct);

            var now = DateTime.UtcNow;
            var bannedUntil = request.BannedUntil is { } until
                ? DateTime.SpecifyKind(until, DateTimeKind.Utc)
                : (DateTime?)null;
            if (bannedUntil is not null && bannedUntil <= now)
                throw new BusinessValidationException(StringConstants.BannedUntilMustBeFuture);
            var activeBans = await dbContext.UserBans.ActiveForUser(target.Id, now).ToListAsync(ct);
            if (activeBans.Count > 1)
                throw new ConflictException(StringConstants.AccountWriteConflict);
            foreach (var activeBan in activeBans)
            {
                activeBan.UnbannedAt = now;
                activeBan.UnbannedByUserId = actor.Id;
                activeBan.UnbanReason = StringConstants.SupersededByNewBan;
            }
            dbContext.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = target.Id,
                BannedAt = now,
                BannedUntil = bannedUntil,
                Reason = request.Reason,
                BannedByUserId = actor.Id,
            });
            AccountWriteCoordinator.EnsureSucceeded(await userManager.UpdateSecurityStampAsync(target));
            await RefreshTokenOps.RevokeAllActiveAsync(dbContext, target.Id, ct);
        }, ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Banned user {UserId}", request.UserId);
    }

    /// <inheritdoc />
    public async Task UnbanUserAsync(UnbanUserRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Unbanning user {UserId}", request.UserId);
        await coordinator.ExecuteAsync(async () =>
        {
            var actor = await coordinator.GetActorAsync(ct);
            var target = await userManager.FindByIdAsync(request.UserId)
                ?? throw new NotFoundException(StringConstants.UserNotFound.Format(request.UserId));
            await coordinator.TouchAsync(target, affectsAdminAvailability: true, ct);
            await EnsureCanActOnAsync(actor, target);
            await dbContext.SaveChangesAsync(ct);
            var now = DateTime.UtcNow;
            var activeBans = await dbContext.UserBans.ActiveForUser(target.Id, now).ToListAsync(ct);
            if (activeBans.Count == 0)
                throw new BusinessValidationException(StringConstants.UserNotCurrentlyBanned);
            if (activeBans.Count > 1)
                throw new ConflictException(StringConstants.AccountWriteConflict);
            foreach (var activeBan in activeBans)
            {
                activeBan.UnbannedAt = now;
                activeBan.UnbannedByUserId = actor.Id;
                activeBan.UnbanReason = request.UnbanReason;
            }
            AccountWriteCoordinator.EnsureSucceeded(await userManager.ResetAccessFailedCountAsync(target));
        }, ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Unbanned user {UserId}", request.UserId);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<UserBanResponse>> QueryAsync(BanQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        logger.LogDebug("Querying user bans");
        IQueryable<UserBan> query = dbContext.UserBans
            .Include(b => b.User)
            .Include(b => b.BannedByUser)
            .Include(b => b.UnbannedByUser);

        if (!string.IsNullOrWhiteSpace(request.TargetUserId))
            query = query.Where(b => b.UserId == request.TargetUserId);

        if (!string.IsNullOrWhiteSpace(request.IssuerUserId))
            query = query.Where(b => b.BannedByUserId == request.IssuerUserId);

        if (request.ActiveOnly)
            query = query.Active(DateTime.UtcNow);

        var result = await query.ToPagedResponseAsync(request, SortMap, b => b.ToResponse(), ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieved {Count} of {Total} user bans", result.Items.Count, result.TotalCount);
        return result;
    }

    private async Task EnsureCanActOnAsync(AppUser actor, AppUser target)
    {
        if (target.IsDeleted)
            throw new ConflictException(StringConstants.UserAlreadyDeleted);
        var actorRoles = await userManager.GetRolesAsync(actor);
        var targetRoles = await userManager.GetRolesAsync(target);

        if (AppRoles.RankOf(targetRoles) >= AppRoles.RankOf(actorRoles))
            throw new AuthorizationException(StringConstants.InsufficientPrivilegeToBan);
    }

}
