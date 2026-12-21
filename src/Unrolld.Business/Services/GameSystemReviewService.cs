using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystemReview;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class GameSystemReviewService(AppDbContext context, IAuthContext authContext) : IGameSystemReviewService
{
    private static readonly SortMap<GameSystemReview> SortMap =
        new SortMap<GameSystemReview>(GameSystemReviewQueryRequest.CreatedAt, SortDirection.Desc, review => review.Id)
            .Add(GameSystemReviewQueryRequest.CreatedAt, review => review.CreatedAt)
            .Add(GameSystemReviewQueryRequest.Rating, review => review.Rating);

    /// <inheritdoc />
    public async Task<PagedResponse<GameSystemReviewResponse>> QueryAsync(Guid gameSystemId,
        GameSystemReviewQueryRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var exists = await context.GameSystems.AsNoTracking().AnyAsync(system => system.Id == gameSystemId, ct);
        if (!exists)
            throw new NotFoundException(StringConstants.GameSystemNotFound);
        var query = context.GameSystemReviews.AsNoTracking()
            .Where(review => review.GameSystemId == gameSystemId && context.GameSystems.Any(system => system.Id == review.GameSystemId));
        return await query.ToPagedResponseAsync(request, SortMap, review => review.ToResponse(), ct);
    }

    /// <inheritdoc />
    public async Task<GameSystemReviewResponse> CreateAsync(Guid gameSystemId, CreateGameSystemReviewRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var authorId = authContext.GetUserIdOrThrow();
        var parent = await GetParentAsync(gameSystemId, ct);
        var now = DateTime.UtcNow;
        var review = new GameSystemReview
        {
            Id = Guid.NewGuid(),
            GameSystemId = gameSystemId,
            AuthorId = authorId,
            Rating = request.Rating,
            Text = request.Text,
            CreatedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond)),
        };
        context.GameSystemReviews.Add(review);
        MarkParentForConcurrencyCheck(parent);
        await context.SaveChangesAsync(ct);
        return review.ToResponse();
    }

    /// <inheritdoc />
    public async Task<GameSystemReviewResponse> UpdateAsync(Guid gameSystemId, Guid reviewId,
        UpdateGameSystemReviewRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var authorId = authContext.GetUserIdOrThrow();
        var parent = await GetParentAsync(gameSystemId, ct);
        var review = await GetReviewAsync(gameSystemId, reviewId, ct);
        if (review.AuthorId != authorId)
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        review.Rating = request.Rating;
        review.Text = request.Text;
        context.Entry(review).Property(item => item.Rating).IsModified = true;
        context.Entry(review).Property(item => item.Text).IsModified = true;
        MarkParentForConcurrencyCheck(parent);
        await context.SaveChangesAsync(ct);
        return review.ToResponse();
    }

    /// <inheritdoc />
    public async Task DeleteAsync(Guid gameSystemId, Guid reviewId, CancellationToken ct = default)
    {
        var actorId = authContext.GetUserIdOrThrow();
        var parent = await GetParentAsync(gameSystemId, ct);
        var review = await GetReviewAsync(gameSystemId, reviewId, ct);
        if (review.AuthorId != actorId && !await authContext.IsAuthorizedAsync(AppPolicies.RequireModerator))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        context.GameSystemReviews.Remove(review);
        MarkParentForConcurrencyCheck(parent);
        await context.SaveChangesAsync(ct);
    }

    private async Task<GameSystem> GetParentAsync(Guid gameSystemId, CancellationToken ct) =>
        await context.GameSystems.SingleOrDefaultAsync(system => system.Id == gameSystemId, ct)
        ?? throw new NotFoundException(StringConstants.GameSystemNotFound);

    private async Task<GameSystemReview> GetReviewAsync(Guid gameSystemId, Guid reviewId, CancellationToken ct) =>
        await context.GameSystemReviews.SingleOrDefaultAsync(review => review.Id == reviewId && review.GameSystemId == gameSystemId, ct)
        ?? throw new NotFoundException(StringConstants.GameSystemReviewNotFound);

    private void MarkParentForConcurrencyCheck(GameSystem parent) =>
        context.Entry(parent).Property(system => system.DeletedAt).IsModified = true;
}
