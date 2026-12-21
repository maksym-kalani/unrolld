using Unrolld.Business.Mappers;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class GameSystemReviewMapperTests
{
    [Fact]
    public void ToResponse_OnReviewWithoutLoadedAuthor_MapsStoredFields()
    {
        // Arrange
        var review = new GameSystemReview
        {
            Id = Guid.NewGuid(),
            AuthorId = "author",
            Rating = 5,
            Text = "  Easy to teach.  ",
            CreatedAt = DateTime.UnixEpoch,
        };

        // Act
        var result = review.ToResponse();

        // Assert
        Assert.Equal(review.Id, result.Id);
        Assert.Equal(review.AuthorId, result.AuthorId);
        Assert.Equal(review.Rating, result.Rating);
        Assert.Equal(review.Text, result.Text);
        Assert.Equal(review.CreatedAt, result.CreatedAt);
    }
}
