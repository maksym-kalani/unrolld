using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Review;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Services;

public class ReviewService(AppDbContext context, IAuthContext authContext) : IReviewService
{
    private static readonly SortMap<Review> SortMap =
        new SortMap<Review>(ReviewQueryRequest.CreatedAt, SortDirection.Desc, review => review.Id)
            .Add(ReviewQueryRequest.CreatedAt, review => review.CreatedAt)
            .Add(ReviewQueryRequest.Rating, review => review.Rating);

    /// <inheritdoc />
    public async Task<PagedResponse<ReviewResponse>> QueryAsync(ReviewQueryRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var query = context.Reviews.AsNoTracking();
        if (request.GameSystemId.HasValue)
            query = query.Where(review => review.GameSystemId == request.GameSystemId.Value);
        if (!string.IsNullOrWhiteSpace(request.AuthorId))
            query = query.Where(review => review.AuthorId == request.AuthorId);
        return await query.ToPagedResponseAsync(request, SortMap, review => review.ToResponse(), ct);
    }

    /// <inheritdoc />
    public async Task<ReviewResponse> CreateAsync(CreateReviewRequest request, CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var authorId = authContext.GetUserIdOrThrow();
        var gameSystemId = request.GameSystemId!.Value;
        await GameSystemTrackingHelper.TrackForWriteAsync(context, gameSystemId, ct);
        var now = DateTime.UtcNow;
        var review = new Review
        {
            Id = Guid.NewGuid(),
            GameSystemId = gameSystemId,
            AuthorId = authorId,
            Rating = request.Rating,
            Text = request.Text,
            CreatedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond)),
        };
        context.Reviews.Add(review);
        await context.SaveChangesAsync(ct);
        return review.ToResponse();
    }

    /// <inheritdoc />
    public async Task<ReviewResponse> UpdateAsync(Guid reviewId, UpdateReviewRequest request,
        CancellationToken ct = default)
    {
        RequestValidationHelper.Validate(request);
        var authorId = authContext.GetUserIdOrThrow();
        var review = await GetReviewAsync(reviewId, ct);
        if (review.AuthorId != authorId)
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        await GameSystemTrackingHelper.TrackForWriteAsync(context, review.GameSystemId, ct);
        review.Rating = request.Rating;
        review.Text = request.Text;
        context.Entry(review).Property(item => item.Rating).IsModified = true;
        context.Entry(review).Property(item => item.Text).IsModified = true;
        await context.SaveChangesAsync(ct);
        return review.ToResponse();
    }

    /// <inheritdoc />
    public async Task DeleteAsync(Guid reviewId, CancellationToken ct = default)
    {
        var actorId = authContext.GetUserIdOrThrow();
        var review = await GetReviewAsync(reviewId, ct);
        if (review.AuthorId != actorId && !await authContext.IsAuthorizedAsync(AppPolicies.RequireModerator))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);
        await GameSystemTrackingHelper.TrackForWriteAsync(context, review.GameSystemId, ct);
        context.Reviews.Remove(review);
        await context.SaveChangesAsync(ct);
    }

    private async Task<Review> GetReviewAsync(Guid reviewId, CancellationToken ct) =>
        await context.Reviews.SingleOrDefaultAsync(review => review.Id == reviewId, ct)
        ?? throw new NotFoundException(StringConstants.ReviewNotFound);
}
