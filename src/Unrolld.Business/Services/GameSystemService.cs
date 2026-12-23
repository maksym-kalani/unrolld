using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class GameSystemService(AppDbContext context, IAuthContext authContext, ILogger<GameSystemService> logger) : IGameSystemService
{
    private static readonly SortMap<GameSystem> SortMap =
        new SortMap<GameSystem>(nameof(GameSystem.Name), SortDirection.Asc, g => g.Id)
            .Add(nameof(GameSystem.Name), g => g.Name)
            .Add(nameof(GameSystem.CreatedAt), g => g.CreatedAt);

    /// <inheritdoc />
    public async Task<PagedResponse<GameSystemResponse>> QueryAsync(GameSystemQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var includeDeletionTime = request.State != GameSystemState.Active;
        if (includeDeletionTime && !await authContext.IsAuthorizedAsync(AppPolicies.RequireModerator))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieving game systems page {Page} size {PageSize}", request.Page, request.PageSize);

        var query = context.GameSystems.AsNoTracking();
        if (includeDeletionTime)
            query = query.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]);
        if (request.State == GameSystemState.Deleted)
            query = query.Where(g => g.DeletedAt != null);
        if (PostgresLikePattern.ForLiteralSubstring(request.Name) is { } pattern)
            query = query.Where(g => EF.Functions.ILike(g.Name, pattern, PostgresLikePattern.EscapeCharacter));

        var result = await query.ToPagedResponseAsync(
            request,
            SortMap,
            RatingProjection(),
            projection =>
            {
                var response = projection.Entity.ToResponse(includeDeletionTime);
                if (projection.Entity.DeletedAt is null)
                {
                    response.RatingSummary = new GameSystemRatingSummary
                    {
                        AverageRating = projection.AverageRating,
                        RatingCount = projection.RatingCount,
                    };
                }

                return response;
            },
            ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieved {Count} of {Total} game systems", result.Items.Count, result.TotalCount);
        return result;
    }

    /// <inheritdoc />
    public async Task<GameSystemResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieving game system {Id}", id);
        var projection = await context.GameSystems.AsNoTracking()
            .Where(g => g.Id == id)
            .Select(RatingProjection())
            .SingleOrDefaultAsync(ct);
        if (projection is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Game system {Id} not found", id);
            return null;
        }

        var response = projection.Entity.ToResponse();
        response.RatingSummary = new GameSystemRatingSummary
        {
            AverageRating = projection.AverageRating,
            RatingCount = projection.RatingCount,
        };
        return response;
    }

    private Expression<Func<GameSystem, GameSystemRatingProjection>> RatingProjection() => g => new GameSystemRatingProjection
    {
        Entity = g,
        RatingCount = g.DeletedAt == null ? context.GameSystemReviews.LongCount(r => r.GameSystemId == g.Id) : 0,
        AverageRating = g.DeletedAt == null && context.GameSystemReviews.Any(r => r.GameSystemId == g.Id)
            ? (decimal?)Math.Round(context.GameSystemReviews
                .Where(r => r.GameSystemId == g.Id)
                .Average(r => (decimal)r.Rating), 1)
            : null,
    };

    /// <inheritdoc />
    public async Task<GameSystemResponse> CreateAsync(CreateGameSystemRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var entity = new GameSystem
        {
            Id = Guid.NewGuid(),
            Name = request.Name,
            Description = request.Description,
            CoverImageUrl = request.CoverImageUrl,
            CreatedAt = DateTime.UtcNow,
        };
        context.GameSystems.Add(entity);
        await context.SaveChangesAsync(ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Created game system {Id} with name {Name}", entity.Id, entity.Name);
        return entity.ToResponse();
    }

    /// <inheritdoc />
    public async Task<GameSystemResponse?> UpdateAsync(Guid id, UpdateGameSystemRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Updating game system {Id}", id);
        var existing = await context.GameSystems.SingleOrDefaultAsync(g => g.Id == id, ct);
        if (existing is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Game system {Id} not found for update", id);
            return null;
        }

        existing.Name = request.Name;
        existing.Description = request.Description;
        existing.CoverImageUrl = request.CoverImageUrl;

        await context.SaveChangesAsync(ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Updated game system {Id}", id);
        return existing.ToResponse();
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Deleting game system {Id}", id);
        var existing = await context.GameSystems.SingleOrDefaultAsync(g => g.Id == id, ct);
        if (existing is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Game system {Id} not found for deletion", id);
            return false;
        }

        existing.DeletedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(ct);
        logger.LogDebug("Deleted game system {Id}", id);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> RestoreAsync(Guid id, CancellationToken ct = default)
    {
        var existing = await context.GameSystems
            .IgnoreQueryFilters([SoftDeleteConfiguration.FilterName])
            .SingleOrDefaultAsync(g => g.Id == id && g.DeletedAt != null, ct);
        if (existing is null)
            return false;

        existing.DeletedAt = null;
        await context.SaveChangesAsync(ct);
        logger.LogDebug("Restored game system {Id}", id);
        return true;
    }
}

internal sealed class GameSystemRatingProjection
{
    public GameSystem Entity { get; init; } = default!;
    public decimal? AverageRating { get; init; }
    public long RatingCount { get; init; }
}
