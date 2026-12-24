using System.Linq.Expressions;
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
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class GameSystemService(AppDbContext context, IAuthContext authContext, IStoredFileService files,
    ILogger<GameSystemService> logger) : IGameSystemService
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
        if (includeDeletionTime && request.Tags is { Length: > 0 })
            throw new BusinessValidationException(StringConstants.GameSystemTagsRequireActiveState);
        if (includeDeletionTime && IsRatingSort(request.SortBy))
            throw new BusinessValidationException(StringConstants.UnsupportedSortField.Format(
                request.SortBy,
                string.Join(", ", SortMap.SupportedFields)));

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieving game systems page {Page} size {PageSize}", request.Page, request.PageSize);

        IQueryable<GameSystem> query = context.GameSystems.AsNoTracking()
            .Include(g => g.Links).Include(g => g.Tags).AsSplitQuery();
        if (includeDeletionTime)
            query = query.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]);
        if (request.State == GameSystemState.Deleted)
            query = query.Where(g => g.DeletedAt != null);
        if (PostgresLikePattern.ForLiteralSubstring(request.Name) is { } pattern)
            query = query.Where(g => EF.Functions.ILike(g.Name, pattern, PostgresLikePattern.EscapeCharacter));
        if (request.Tags is { Length: > 0 })
        {
            var tags = request.Tags.Distinct(StringComparer.Ordinal).ToArray();
            var requiredTagCount = tags.Length;
            query = query.Where(g => g.Tags.Count(tag => tags.Contains(tag.Value)) == requiredTagCount);
        }

        var result = IsRatingSort(request.SortBy)
            ? await QueryByRatingAsync(query, request, ct)
            : await query.ToPagedResponseAsync(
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
    public async Task<GameSystemDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieving game system {Id}", id);
        var projection = await context.GameSystems.AsNoTracking()
            .Include(g => g.Links).Include(g => g.Tags).AsSplitQuery()
            .Where(g => g.Id == id)
            .Select(RatingProjection())
            .SingleOrDefaultAsync(ct);
        if (projection is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Game system {Id} not found", id);
            return null;
        }

        var staff = await authContext.IsAuthorizedAsync(AppPolicies.RequireModerator);
        var attachments = await context.StoredFiles.AsNoTracking()
            .Where(file => file.Kind == StoredFileKind.Attachment && file.GameSystemId == id)
            .OrderByDescending(file => file.CreatedAt).ThenBy(file => file.Id)
            .Select(file => StoredFileMapper.ToAttachmentResponse(file.Id, file.FileName, file.Size,
                staff ? file.UploaderId : null))
            .ToListAsync(ct);
        var response = projection.Entity.ToDetailResponse(attachments);
        response.RatingSummary = new GameSystemRatingSummary
        {
            AverageRating = projection.AverageRating,
            RatingCount = projection.RatingCount,
        };
        return response;
    }

    private async Task<PagedResponse<GameSystemResponse>> QueryByRatingAsync(
        IQueryable<GameSystem> query,
        GameSystemQueryRequest request,
        CancellationToken ct)
    {
        var totalCount = await query.CountAsync(ct);
        var offset = (long)(request.Page - 1) * request.PageSize;
        if (offset > int.MaxValue)
            throw new BusinessValidationException(StringConstants.PageTooLarge);

        var projected = query.Select(RatingProjection());
        var descending = request.SortDirection == SortDirection.Desc;
        IOrderedQueryable<GameSystemRatingProjection> ordered;
        if (request.SortBy?.Equals(nameof(GameSystemRatingSummary.RatingCount), StringComparison.OrdinalIgnoreCase) == true)
        {
            ordered = descending
                ? projected.OrderByDescending(item => item.RatingCount)
                : projected.OrderBy(item => item.RatingCount);
        }
        else
        {
            ordered = projected.OrderBy(item => item.AverageRating == null);
            ordered = descending
                ? ordered.ThenByDescending(item => item.AverageRating)
                : ordered.ThenBy(item => item.AverageRating);
        }

        var items = await ordered
            .ThenBy(item => item.Entity.Id)
            .Skip((int)offset)
            .Take(request.PageSize)
            .ToListAsync(ct);
        return new PagedResponse<GameSystemResponse>
        {
            Items = items.Select(projection =>
            {
                var response = projection.Entity.ToResponse();
                response.RatingSummary = new GameSystemRatingSummary
                {
                    AverageRating = projection.AverageRating,
                    RatingCount = projection.RatingCount,
                };
                return response;
            }).ToList(),
            Page = request.Page,
            PageSize = request.PageSize,
            TotalCount = totalCount,
        };
    }

    private static bool IsRatingSort(string? sortBy) =>
        sortBy?.Equals(nameof(GameSystemRatingSummary.RatingCount), StringComparison.OrdinalIgnoreCase) == true
        || sortBy?.Equals(nameof(GameSystemRatingSummary.AverageRating), StringComparison.OrdinalIgnoreCase) == true;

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
            CreatedAt = DateTime.UtcNow,
        };
        foreach (var link in request.Links ?? [])
            entity.Links.Add(new GameSystemLink
            {
                Id = Guid.NewGuid(),
                Name = link!.Name,
                Url = link.Url,
            });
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
        var existing = await context.GameSystems.Include(g => g.Links).Include(g => g.Tags).AsSplitQuery()
            .SingleOrDefaultAsync(g => g.Id == id, ct);
        if (existing is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Game system {Id} not found for update", id);
            return null;
        }

        context.Entry(existing).Property(system => system.DeletedAt).IsModified = true;
        existing.Name = request.Name;
        existing.Description = request.Description;
        existing.Links.Clear();
        foreach (var link in request.Links ?? [])
        {
            var entity = new GameSystemLink
            {
                Id = Guid.NewGuid(),
                Name = link!.Name,
                Url = link.Url,
            };
            existing.Links.Add(entity);
            context.GameSystemLinks.Add(entity);
        }

        await context.SaveChangesAsync(ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Updated game system {Id}", id);
        return existing.ToResponse();
    }

    /// <inheritdoc />
    public async Task AddTagAsync(Guid id, GameSystemTagRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        await GameSystemTrackingHelper.TrackForWriteAsync(context, id, ct);
        context.GameSystemTags.Add(new GameSystemTag
        {
            Id = Guid.NewGuid(),
            GameSystemId = id,
            Value = request.Value,
        });
        await context.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task RemoveTagAsync(Guid id, GameSystemTagRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var system = await context.GameSystems.Include(g => g.Tags.Where(tag => tag.Value == request.Value))
            .SingleOrDefaultAsync(g => g.Id == id, ct)
            ?? throw new NotFoundException(StringConstants.GameSystemNotFound);
        var tag = system.Tags.SingleOrDefault(tag => tag.Value == request.Value);
        if (tag is null)
            return;

        context.Entry(system).Property(g => g.DeletedAt).IsModified = true;
        context.GameSystemTags.Remove(tag);
        await context.SaveChangesAsync(ct);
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

    /// <inheritdoc />
    public Task<(StoredFilePictureResponse Picture, bool Created)> SetCatalogPictureAsync(Guid gameSystemId,
        StoredFileCatalogPictureSlot slot, string fileName, string mediaType, Stream content, CancellationToken ct = default) =>
        files.SavePictureAsync(token => LockPictureSlotAsync(gameSystemId, slot, token), authContext.GetUserIdOrThrow(),
            StoredFileLimits.CatalogPictureBytes, fileName, mediaType, content, ct);

    /// <inheritdoc />
    public Task RemoveCatalogPictureAsync(Guid gameSystemId, StoredFileCatalogPictureSlot slot,
        CancellationToken ct = default) =>
        files.DeletePictureAsync(token => LockPictureSlotAsync(gameSystemId, slot, token), ct);

    /// <inheritdoc />
    public Task<StoredFileAttachmentResponse> WriteAttachmentAsync(Guid gameSystemId, Guid? fileId,
        string fileName, string mediaType, Stream content, CancellationToken ct = default) =>
        files.SaveAttachmentAsync(gameSystemId, fileId, token => PrepareAttachmentWriteAsync(gameSystemId, fileId, token),
            authContext.GetUserIdOrThrow(), fileName, mediaType, content, ct);

    /// <inheritdoc />
    public Task RemoveAttachmentAsync(Guid gameSystemId, Guid fileId, CancellationToken ct = default) =>
        files.DeleteAttachmentAsync(gameSystemId, fileId,
            token => GameSystemTrackingHelper.TrackForWriteAsync(context, gameSystemId, token), ct);

    private async Task<PropertyEntry> LockPictureSlotAsync(Guid gameSystemId, StoredFileCatalogPictureSlot slot,
        CancellationToken ct)
    {
        var system = await GameSystemTrackingHelper.TrackForWriteAsync(context, gameSystemId, ct);
        var entry = context.Entry(system);
        var picture = slot == StoredFileCatalogPictureSlot.Logo
            ? entry.Property(x => x.LogoId) : entry.Property(x => x.ArtworkId);
        await context.SaveChangesAsync(ct);
        var current = await entry.GetDatabaseValuesAsync(ct);
        if (current is null || current.GetValue<Guid?>(picture.Metadata.Name) != picture.CurrentValue)
            throw new ConflictException(StringConstants.StoredFileChangedConcurrently);
        return picture;
    }

    private async Task PrepareAttachmentWriteAsync(Guid gameSystemId, Guid? fileId, CancellationToken ct)
    {
        await GameSystemTrackingHelper.TrackForWriteAsync(context, gameSystemId, ct);
        if (fileId is null && await context.StoredFiles.CountAsync(file => file.GameSystemId == gameSystemId, ct)
            >= StoredFileLimits.AttachmentsPerSystem)
            throw new ConflictException(StringConstants.StoredFileAttachmentCapReached);
    }
}

internal sealed class GameSystemRatingProjection
{
    public GameSystem Entity { get; init; } = default!;
    public decimal? AverageRating { get; init; }
    public long RatingCount { get; init; }
}
