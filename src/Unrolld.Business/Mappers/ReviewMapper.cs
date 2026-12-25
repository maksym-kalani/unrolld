using Unrolld.Business.Models.Review;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class ReviewMapper
{
    public static ReviewResponse ToResponse(this Review review) => new()
    {
        Id = review.Id,
        Rating = review.Rating,
        Text = review.Text,
        AuthorId = review.AuthorId,
        CreatedAt = review.CreatedAt,
    };
}
