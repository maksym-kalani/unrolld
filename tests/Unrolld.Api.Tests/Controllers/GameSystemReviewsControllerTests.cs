using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystemReview;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public sealed class GameSystemReviewsControllerTests
{
    private readonly IGameSystemReviewService _service = Substitute.For<IGameSystemReviewService>();
    private readonly GameSystemReviewsController sut;
    private readonly Guid _systemId = Guid.NewGuid();

    public GameSystemReviewsControllerTests() => sut = new GameSystemReviewsController(_service);

    [Fact]
    public async Task Query_OnSuccess_ReturnsServicePage()
    {
        // Arrange
        var request = new GameSystemReviewQueryRequest { Page = 2 };
        var page = new PagedResponse<GameSystemReviewResponse> { Page = 2, PageSize = 20, TotalCount = 0, Items = [] };
        _service.QueryAsync(_systemId, request, default).Returns(page);

        // Act
        var result = await sut.Query(_systemId, request, default);

        // Assert
        Assert.Same(page, result.Value);
    }

    [Fact]
    public async Task Create_OnSuccess_ReturnsReviewAndNestedItemLocation()
    {
        // Arrange
        var request = new CreateGameSystemReviewRequest { Rating = 4, Text = "Clear" };
        var review = new GameSystemReviewResponse { Id = Guid.NewGuid() };
        _service.CreateAsync(_systemId, request, default).Returns(review);

        // Act
        var result = await sut.Create(_systemId, request, default);

        // Assert
        var created = Assert.IsType<CreatedResult>(result.Result);
        Assert.Equal($"/api/game-systems/{_systemId}/reviews/{review.Id}", created.Location);
        Assert.Same(review, created.Value);
    }

    [Fact]
    public async Task Update_OnSuccess_ReturnsSavedReview()
    {
        // Arrange
        var request = new UpdateGameSystemReviewRequest { Rating = 5, Text = "Updated" };
        var review = new GameSystemReviewResponse { Id = Guid.NewGuid() };
        _service.UpdateAsync(_systemId, review.Id, request, default).Returns(review);

        // Act
        var result = await sut.Update(_systemId, review.Id, request, default);

        // Assert
        Assert.Same(review, result.Value);
    }

    [Fact]
    public async Task Delete_OnSuccess_ForwardsBothIdsAndReturnsNoContent()
    {
        // Arrange
        var id = Guid.NewGuid();
        using var cancellation = new CancellationTokenSource();

        // Act
        var result = await sut.Delete(_systemId, id, cancellation.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _service.Received(1).DeleteAsync(_systemId, id, cancellation.Token);
    }
}
