using System.Linq.Expressions;
using Unrolld.Business.Models.Review;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class ReviewMapper
{
    public static Expression<Func<Review, ReviewListItemResponse>> ListProjection(IQueryable<User> visibleAuthors) =>
        review => new ReviewListItemResponse
        {
            Id = review.Id,
            Rating = review.Rating,
            Text = review.Text,
            AuthorId = review.AuthorId,
            CreatedAt = review.CreatedAt,
            GameId = review.GameId,
            GameName = review.Game.Name,
            GameLogoId = review.Game.LogoId,
            Author = visibleAuthors.Where(user => user.Id == review.AuthorId)
                .Select(user => new UserResponse
                {
                    Id = user.Id,
                    UserName = user.UserName ?? string.Empty,
                    ProfilePictureId = user.ProfilePictureId,
                }).FirstOrDefault(),
        };

    public static ReviewResponse ToResponse(this Review review) => new()
    {
        Id = review.Id,
        Rating = review.Rating,
        Text = review.Text,
        AuthorId = review.AuthorId,
        CreatedAt = review.CreatedAt,
    };
}
