using System.Data;
using System.Linq.Expressions;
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
using Unrolld.Business.Models.Game;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class GameService(AppDbContext context, IAuthContext authContext, IStoredFileService files,
    ILogger<GameService> logger) : IGameService
{
    private static readonly SortMap<Game> SortMap =
        new SortMap<Game>(nameof(Game.Name), SortDirection.Asc, g => g.Id)
            .Add(nameof(Game.Name), g => g.Name)
            .Add(nameof(Game.CreatedAt), g => g.CreatedAt);

    /// <inheritdoc />
    public async Task<PagedResponse<GameResponse>> QueryAsync(GameQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var includeDeletionTime = request.State != GameState.Active;
        if (includeDeletionTime && !await authContext.IsAuthorizedAsync(AppPolicies.RequireModerator))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        if (includeDeletionTime && request.Tags is { Length: > 0 })
            throw new BusinessValidationException(StringConstants.GameTagsRequireActiveState);
        var ratingSort = IsRatingSort(request.SortBy);
        var favoriteCountSort = request.SortBy?.Equals(nameof(GameResponse.FavoriteCount), StringComparison.OrdinalIgnoreCase) == true;
        var selectionSort = favoriteCountSort
            || request.SortBy?.Equals(nameof(GameResponse.WishlistCount), StringComparison.OrdinalIgnoreCase) == true;
        if (includeDeletionTime && (ratingSort || selectionSort))
            throw new BusinessValidationException(StringConstants.UnsupportedSortField.Format(
                request.SortBy,
                string.Join(", ", SortMap.SupportedFields)));

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieving games page {Page} size {PageSize}", request.Page, request.PageSize);

        IQueryable<Game> query = context.Games.AsNoTracking()
            .Include(g => g.Links).Include(g => g.Tags).AsSplitQuery();
        if (includeDeletionTime)
            query = query.IgnoreQueryFilters([QueryFilterNames.SoftDelete]);
        if (request.State == GameState.Deleted)
            query = query.Where(g => g.DeletedAt != null);
        if (PostgresLikePattern.ForLiteralSubstring(request.Name) is { } pattern)
            query = query.Where(g => EF.Functions.ILike(g.Name, pattern, PostgresLikePattern.EscapeCharacter));
        if (request.Tags is { Length: > 0 })
        {
            var tags = request.Tags.Distinct(StringComparer.Ordinal).ToArray();
            var requiredTagCount = tags.Length;
            query = query.Where(g => g.Tags.Count(tag => tags.Contains(tag.Value)) == requiredTagCount);
        }

        GameResponse Map(GameRatingProjection item) => ApplyReadFields(item.Entity.ToResponse(includeDeletionTime), item);

        if ((request.FavoriteUserId ?? request.WishlistUserId) is { } userId)
        {
            var visible = context.VisibleDirectoryUsers(DateTime.UtcNow);
            var selections = request.FavoriteUserId.HasValue
                ? context.UserFavoriteGames.Where(row => row.UserId == userId).Select(row => new { row.GameId, row.AddedAt })
                : context.UserWishlistGames.Where(row => row.UserId == userId).Select(row => new { row.GameId, row.AddedAt });
            query = query.Where(game => visible.Any(user => user.Id == userId)
                && selections.Any(row => row.GameId == game.Id));
            if (string.Equals(request.SortBy, "AddedAt", StringComparison.OrdinalIgnoreCase))
            {
                Expression<Func<Game, DateTime>> key = game => selections.Where(row => row.GameId == game.Id)
                    .Select(row => row.AddedAt).First();
                return await query.ToPagedResponseAsync(request, source => OrderBySelection(source, key, request.SortDirection),
                    CatalogProjection(), Map, ct);
            }
        }

        var result = (ratingSort, selectionSort) switch
        {
            (true, _) => await QueryByRatingAsync(query, request, ct),
            (_, true) => await query.ToPagedResponseAsync(
                request,
                source => OrderBySelectionCount(source, favoriteCountSort, request.SortDirection),
                CatalogProjection(),
                Map,
                ct),
            _ => await query.ToPagedResponseAsync(request, SortMap, CatalogProjection(), Map, ct),
        };
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieved {Count} of {Total} games", result.Items.Count, result.TotalCount);
        return result;
    }

    /// <inheritdoc />
    public async Task<GameDetailResponse?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Retrieving game {Id}", id);
        var projection = await context.Games.AsNoTracking()
            .Include(g => g.Links).Include(g => g.Tags).AsSplitQuery()
            .Where(g => g.Id == id)
            .Select(CatalogProjection())
            .SingleOrDefaultAsync(ct);
        if (projection is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Game {Id} not found", id);
            return null;
        }

        var staff = await authContext.IsAuthorizedAsync(AppPolicies.RequireModerator);
        var attachments = await context.StoredFiles.AsNoTracking()
            .Where(file => file.Kind == StoredFileKind.Attachment && file.GameId == id)
            .OrderByDescending(file => file.CreatedAt).ThenBy(file => file.Id)
            .Select(file => StoredFileMapper.ToAttachmentResponse(file.Id, file.FileName, file.Size,
                staff ? file.UploaderId : null))
            .ToListAsync(ct);
        return ApplyReadFields(projection.Entity.ToDetailResponse(attachments), projection);
    }

    private IOrderedQueryable<Game> OrderBySelectionCount(
        IQueryable<Game> query,
        bool favoriteCount,
        SortDirection direction)
    {
        Expression<Func<Game, long>> key = favoriteCount
            ? game => context.UserFavoriteGames.LongCount(selection => selection.GameId == game.Id)
            : game => context.UserWishlistGames.LongCount(selection => selection.GameId == game.Id);
        return OrderBySelection(query, key, direction);
    }

    private static IOrderedQueryable<Game> OrderBySelection<TKey>(IQueryable<Game> query,
        Expression<Func<Game, TKey>> key, SortDirection direction)
    {
        var ordered = direction == SortDirection.Desc ? query.OrderByDescending(key) : query.OrderBy(key);
        return ordered.ThenBy(game => game.Id);
    }

    private async Task<PagedResponse<GameResponse>> QueryByRatingAsync(
        IQueryable<Game> query,
        GameQueryRequest request,
        CancellationToken ct)
    {
        var totalCount = await query.CountAsync(ct);
        var offset = (long)(request.Page - 1) * request.PageSize;
        if (offset > int.MaxValue)
            throw new BusinessValidationException(StringConstants.PageTooLarge);

        var projected = query.Select(CatalogProjection());
        var descending = request.SortDirection == SortDirection.Desc;
        IOrderedQueryable<GameRatingProjection> ordered;
        if (request.SortBy?.Equals(nameof(GameRatingSummary.RatingCount), StringComparison.OrdinalIgnoreCase) == true)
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
        return new PagedResponse<GameResponse>
        {
            Items = items.Select(item => ApplyReadFields(item.Entity.ToResponse(), item)).ToList(),
            Page = request.Page,
            PageSize = request.PageSize,
            TotalCount = totalCount,
        };
    }

    private static bool IsRatingSort(string? sortBy) =>
        sortBy?.Equals(nameof(GameRatingSummary.RatingCount), StringComparison.OrdinalIgnoreCase) == true
        || sortBy?.Equals(nameof(GameRatingSummary.AverageRating), StringComparison.OrdinalIgnoreCase) == true;

    private static T ApplyReadFields<T>(T response, GameRatingProjection item) where T : GameResponse
    {
        if (item.Entity.DeletedAt is null)
        {
            response.RatingSummary = new GameRatingSummary
            {
                AverageRating = item.AverageRating,
                RatingCount = item.RatingCount,
            };
            response.FavoriteCount = item.FavoriteCount;
            response.WishlistCount = item.WishlistCount;
        }

        return response;
    }

    private Expression<Func<Game, GameRatingProjection>> CatalogProjection() => g => new GameRatingProjection
    {
        Entity = g,
        FavoriteCount = g.DeletedAt == null ? context.UserFavoriteGames.LongCount(item => item.GameId == g.Id) : 0,
        WishlistCount = g.DeletedAt == null ? context.UserWishlistGames.LongCount(item => item.GameId == g.Id) : 0,
        RatingCount = g.DeletedAt == null ? context.Reviews.LongCount(r => r.GameId == g.Id) : 0,
        AverageRating = g.DeletedAt == null && context.Reviews.Any(r => r.GameId == g.Id)
            ? (decimal?)Math.Round(context.Reviews
                .Where(r => r.GameId == g.Id)
                .Average(r => (decimal)r.Rating), 1)
            : null,
    };

    /// <inheritdoc />
    public async Task<GameResponse> CreateAsync(CreateGameRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var entity = request.ToEntity();
        context.Games.Add(entity);
        await context.SaveChangesAsync(ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Created game {Id} with name {Name}", entity.Id, entity.Name);
        return entity.ToResponse();
    }

    /// <inheritdoc />
    public async Task<GameResponse?> UpdateAsync(long id, UpdateGameRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Updating game {Id}", id);
        var existing = await context.Games.Include(g => g.Links).Include(g => g.Tags).AsSplitQuery()
            .SingleOrDefaultAsync(g => g.Id == id, ct);
        if (existing is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Game {Id} not found for update", id);
            return null;
        }

        context.Entry(existing).Property(game => game.DeletedAt).IsModified = true;
        existing.ApplyContent(request);
        foreach (var link in existing.Links)
            context.GameLinks.Add(link);

        await context.SaveChangesAsync(ct);
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Updated game {Id}", id);
        return existing.ToResponse();
    }

    /// <inheritdoc />
    public async Task AddTagAsync(long id, GameTagRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        await GameTrackingHelper.TrackForWriteAsync(context, id, ct);
        context.GameTags.Add(new GameTag
        {
            GameId = id,
            Value = request.Value,
        });
        await context.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task RemoveTagAsync(long id, GameTagRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var game = await context.Games.Include(g => g.Tags.Where(tag => tag.Value == request.Value))
            .SingleOrDefaultAsync(g => g.Id == id, ct)
            ?? throw new NotFoundException(StringConstants.GameNotFound);
        var tag = game.Tags.SingleOrDefault(tag => tag.Value == request.Value);
        if (tag is null)
            return;

        context.Entry(game).Property(g => g.DeletedAt).IsModified = true;
        context.GameTags.Remove(tag);
        await context.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(long id, CancellationToken ct = default)
    {
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Deleting game {Id}", id);
        var existing = await context.Games.SingleOrDefaultAsync(g => g.Id == id, ct);
        if (existing is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("Game {Id} not found for deletion", id);
            return false;
        }

        existing.DeletedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(ct);
        logger.LogDebug("Deleted game {Id}", id);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> RestoreAsync(long id, CancellationToken ct = default)
    {
        var existing = await context.Games
            .IgnoreQueryFilters([QueryFilterNames.SoftDelete])
            .SingleOrDefaultAsync(g => g.Id == id && g.DeletedAt != null, ct);
        if (existing is null)
            return false;

        existing.DeletedAt = null;
        await context.SaveChangesAsync(ct);
        logger.LogDebug("Restored game {Id}", id);
        return true;
    }

    /// <inheritdoc />
    public async Task<(StoredFilePictureResponse Picture, bool Created)> SetCatalogPictureAsync(long gameId,
        StoredFileCatalogPictureSlot slot, string fileName, string mediaType, Stream content, CancellationToken ct = default)
    {
        var uploaderId = authContext.GetUserIdOrThrow();
        var staged = await files.StageAsync(StoredFileKind.Picture, StoredFileLimits.CatalogPictureBytes,
            fileName, mediaType, content, ct);
        IDbContextTransaction? transaction = null;
        var commitAttempted = false;
        try
        {
            transaction = await context.Database.BeginTransactionAsync(ct);
            var game = await LockPictureSlotAsync(gameId, slot, ct);
            var previousId = slot == StoredFileCatalogPictureSlot.Logo ? game.LogoId : game.ArtworkId;
            var previous = previousId is { } id ? await FindPictureAsync(id, ct) : null;
            var picture = staged.ToEntity(StoredFileKind.Picture, uploaderId);
            context.StoredFiles.Add(picture);
            await context.SaveChangesAsync(ct);
            SetPictureId(game, slot, picture.Id);
            if (previous is not null)
                context.StoredFiles.Remove(previous);
            await context.SaveChangesAsync(ct);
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
    public async Task RemoveCatalogPictureAsync(long gameId, StoredFileCatalogPictureSlot slot,
        CancellationToken ct = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var game = await LockPictureSlotAsync(gameId, slot, ct);
        var pictureId = slot == StoredFileCatalogPictureSlot.Logo ? game.LogoId : game.ArtworkId;
        if (pictureId is not { } id)
            throw new NotFoundException(StringConstants.StoredFileNotFound);
        var picture = await FindPictureAsync(id, ct);
        SetPictureId(game, slot, null);
        context.StoredFiles.Remove(picture);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        files.CleanUpBlob(picture.BlobKey, picture.Id);
    }

    /// <inheritdoc />
    public Task<StoredFileAttachmentResponse> WriteAttachmentAsync(long gameId, long? fileId,
        string fileName, string mediaType, Stream content, CancellationToken ct = default) => fileId is { } id
        ? ReplaceAttachmentAsync(gameId, id, fileName, mediaType, content, ct)
        : AddAttachmentAsync(gameId, fileName, mediaType, content, ct);

    private async Task<StoredFileAttachmentResponse> AddAttachmentAsync(long gameId, string fileName,
        string mediaType, Stream content, CancellationToken ct)
    {
        var uploaderId = authContext.GetUserIdOrThrow();
        var staged = await files.StageAsync(StoredFileKind.Attachment, StoredFileLimits.AttachmentBytes,
            fileName, mediaType, content, ct);
        IDbContextTransaction? transaction = null;
        var commitAttempted = false;
        try
        {
            transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await GameTrackingHelper.TrackForWriteAsync(context, gameId, ct);
            if (await context.StoredFiles.CountAsync(file => file.GameId == gameId, ct)
                >= StoredFileLimits.AttachmentsPerGame)
                throw new ConflictException(StringConstants.StoredFileAttachmentCapReached);
            var file = staged.ToEntity(StoredFileKind.Attachment, uploaderId, gameId);
            context.StoredFiles.Add(file);
            await context.SaveChangesAsync(ct);
            commitAttempted = true;
            await transaction.CommitAsync(ct);
            return file.ToAttachmentResponse();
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

    private async Task<StoredFileAttachmentResponse> ReplaceAttachmentAsync(long gameId, long fileId,
        string fileName, string mediaType, Stream content, CancellationToken ct)
    {
        var uploaderId = authContext.GetUserIdOrThrow();
        var staged = await files.StageAsync(StoredFileKind.Attachment, StoredFileLimits.AttachmentBytes,
            fileName, mediaType, content, ct);
        IDbContextTransaction? transaction = null;
        var commitAttempted = false;
        try
        {
            transaction = await context.Database.BeginTransactionAsync(ct);
            await GameTrackingHelper.TrackForWriteAsync(context, gameId, ct);
            var file = await FindAttachmentAsync(gameId, fileId, ct);
            var previousBlob = file.BlobKey;
            file.ApplyContent(staged, uploaderId);
            await context.SaveChangesAsync(ct);
            commitAttempted = true;
            await transaction.CommitAsync(ct);
            files.CleanUpBlob(previousBlob, file.Id);
            return file.ToAttachmentResponse();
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
    public async Task RemoveAttachmentAsync(long gameId, long fileId, CancellationToken ct = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await GameTrackingHelper.TrackForWriteAsync(context, gameId, ct);
        var file = await FindAttachmentAsync(gameId, fileId, ct);
        context.StoredFiles.Remove(file);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        files.CleanUpBlob(file.BlobKey, file.Id);
    }

    private async Task<Game> LockPictureSlotAsync(long gameId, StoredFileCatalogPictureSlot slot,
        CancellationToken ct)
    {
        var game = await GameTrackingHelper.TrackForWriteAsync(context, gameId, ct);
        var propertyName = slot == StoredFileCatalogPictureSlot.Logo ? nameof(Game.LogoId) : nameof(Game.ArtworkId);
        var pictureId = slot == StoredFileCatalogPictureSlot.Logo ? game.LogoId : game.ArtworkId;
        await context.SaveChangesAsync(ct);
        var current = await context.Entry(game).GetDatabaseValuesAsync(ct);
        if (current is null || current.GetValue<long?>(propertyName) != pictureId)
            throw new ConflictException(StringConstants.StoredFileChangedConcurrently);
        return game;
    }

    private static void SetPictureId(Game game, StoredFileCatalogPictureSlot slot, long? pictureId)
    {
        if (slot == StoredFileCatalogPictureSlot.Logo)
            game.LogoId = pictureId;
        else
            game.ArtworkId = pictureId;
    }

    private Task<StoredFile> FindPictureAsync(long pictureId, CancellationToken ct) =>
        context.StoredFiles.SingleAsync(file => file.Id == pictureId && file.Kind == StoredFileKind.Picture, ct);

    private async Task<StoredFile> FindAttachmentAsync(long gameId, long fileId, CancellationToken ct) =>
        await context.StoredFiles.SingleOrDefaultAsync(file => file.Id == fileId && file.Kind == StoredFileKind.Attachment
            && file.GameId == gameId, ct) ?? throw new NotFoundException(StringConstants.StoredFileNotFound);
}

internal sealed class GameRatingProjection
{
    public Game Entity { get; init; } = default!;
    public decimal? AverageRating { get; init; }
    public long RatingCount { get; init; }
    public long FavoriteCount { get; init; }
    public long WishlistCount { get; init; }
}
