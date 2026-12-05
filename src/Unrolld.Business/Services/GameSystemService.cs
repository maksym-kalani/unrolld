using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class GameSystemService(AppDbContext context, ILogger<GameSystemService> logger) : IGameSystemService
{
    private static readonly SortMap<GameSystem> SortMap =
        new SortMap<GameSystem>(nameof(GameSystem.Name), SortDirection.Asc, g => g.Id)
            .Add(nameof(GameSystem.Name), g => g.Name)
            .Add(nameof(GameSystem.CreatedAt), g => g.CreatedAt);

    /// <inheritdoc />
    public async Task<PagedResponse<GameSystemResponse>> GetAllAsync(GameSystemQueryRequest request, CancellationToken ct = default)
    {
        RequestValidation.Validate(request);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieving game systems page {Page} size {PageSize}", request.Page, request.PageSize);

        IQueryable<GameSystem> query = context.GameSystems;
        if (PostgresLikePattern.ForLiteralSubstring(request.Name) is { } pattern)
            query = query.Where(g => EF.Functions.ILike(g.Name, pattern, PostgresLikePattern.EscapeCharacter));

        var result = await query.ToPagedResponseAsync(request, SortMap, e => e.ToResponse(), ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieved {Count} of {Total} game systems", result.Items.Count, result.TotalCount);
        return result;
    }

    /// <inheritdoc />
    public async Task<GameSystemResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieving game system {Id}", id);
        var entity = await context.GameSystems.FindAsync([id], ct);
        if (entity is null && logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Game system {Id} not found", id);
        return entity?.ToResponse();
    }

    /// <inheritdoc />
    public async Task<GameSystemResponse> CreateAsync(CreateGameSystemRequest request, CancellationToken ct = default)
    {
        RequestValidation.Validate(request);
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
        RequestValidation.Validate(request);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Updating game system {Id}", id);
        var existing = await context.GameSystems.FindAsync([id], ct);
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
        var existing = await context.GameSystems.FindAsync([id], ct);
        if (existing is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Game system {Id} not found for deletion", id);
            return false;
        }

        context.GameSystems.Remove(existing);
        await context.SaveChangesAsync(ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Deleted game system {Id}", id);
        return true;
    }
}
