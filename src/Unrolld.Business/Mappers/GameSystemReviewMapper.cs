using Unrolld.Business.Models.GameSystemReview;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class GameSystemReviewMapper
{
    public static GameSystemReviewResponse ToResponse(this GameSystemReview review) => new()
    {
        Id = review.Id,
        Rating = review.Rating,
        Text = review.Text,
        AuthorId = review.AuthorId,
        CreatedAt = review.CreatedAt,
    };
}
