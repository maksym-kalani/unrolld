using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Review;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public sealed class ReviewsControllerTests
{
    private readonly IReviewService _service = Substitute.For<IReviewService>();
    private readonly ReviewsController sut;

    public ReviewsControllerTests() => sut = new ReviewsController(_service);

    [Fact]
    public async Task Query_OnSuccess_ReturnsServicePage()
    {
        // Arrange
        var request = new ReviewQueryRequest { Page = 2 };
        var page = new PagedResponse<ReviewResponse> { Page = 2, PageSize = 20, TotalCount = 0, Items = [] };
        _service.QueryAsync(request, default).Returns(page);

        // Act
        var result = await sut.Query(request, default);

        // Assert
        Assert.Same(page, result.Value);
    }

    [Fact]
    public async Task Create_OnSuccess_ReturnsReviewAndFlatItemLocation()
    {
        // Arrange
        var request = new CreateReviewRequest { GameSystemId = Guid.NewGuid(), Rating = 4, Text = "Clear" };
        var review = new ReviewResponse { Id = Guid.NewGuid() };
        _service.CreateAsync(request, default).Returns(review);

        // Act
        var result = await sut.Create(request, default);

        // Assert
        var created = Assert.IsType<CreatedResult>(result.Result);
        Assert.Equal($"/api/reviews/{review.Id}", created.Location);
        Assert.Same(review, created.Value);
    }

    [Fact]
    public async Task Update_OnSuccess_ReturnsSavedReview()
    {
        // Arrange
        var request = new UpdateReviewRequest { Rating = 5, Text = "Updated" };
        var review = new ReviewResponse { Id = Guid.NewGuid() };
        _service.UpdateAsync(review.Id, request, default).Returns(review);

        // Act
        var result = await sut.Update(review.Id, request, default);

        // Assert
        Assert.Same(review, result.Value);
    }

    [Fact]
    public async Task Delete_OnSuccess_ForwardsReviewIdAndReturnsNoContent()
    {
        // Arrange
        var id = Guid.NewGuid();
        using var cancellation = new CancellationTokenSource();

        // Act
        var result = await sut.Delete(id, cancellation.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _service.Received(1).DeleteAsync(id, cancellation.Token);
    }
}
