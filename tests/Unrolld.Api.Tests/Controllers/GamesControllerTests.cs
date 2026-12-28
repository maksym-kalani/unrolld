using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Game;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public class GamesControllerTests
{
    private readonly IGameService _service = Substitute.For<IGameService>();
    private readonly GamesController sut;

    public GamesControllerTests()
    {
        sut = new GamesController(_service)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
    }

    [Fact]
    public async Task Query_OnSuccess_ReturnsServiceEnvelope()
    {
        // Arrange
        var request = new GameQueryRequest { Page = 2, PageSize = 10, Name = "d" };
        var expected = new PagedResponse<GameResponse>
        {
            Items = [new() { Id = Guid.NewGuid(), Name = "D&D 5e" }],
            Page = 2,
            PageSize = 10,
            TotalCount = 11,
        };
        _service.QueryAsync(request, Arg.Any<CancellationToken>()).Returns(expected);

        // Act
        var result = await sut.Query(request, default);

        // Assert
        Assert.Same(expected, result.Value);
        await _service.Received(1).QueryAsync(request, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetById_OnFound_ReturnsItem()
    {
        // Arrange
        var id = Guid.NewGuid();
        var expected = new GameDetailResponse { Id = id, Name = "D&D 5e" };
        _service.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns(expected);

        // Act
        var result = await sut.GetById(id, default);

        // Assert
        Assert.Equal("D&D 5e", result.Value!.Name);
    }

    [Fact]
    public async Task GetById_OnNotFound_ReturnsNotFound()
    {
        // Arrange
        _service.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((GameDetailResponse?)null);

        // Act
        var result = await sut.GetById(Guid.NewGuid(), default);

        // Assert
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task Create_OnSuccess_ReturnsCreatedAtAction()
    {
        // Arrange
        var request = new CreateGameRequest { Name = "Shadowrun" };
        var created = new GameResponse { Id = Guid.NewGuid(), Name = "Shadowrun" };
        _service.CreateAsync(request, Arg.Any<CancellationToken>()).Returns(created);

        // Act
        var result = await sut.Create(request, default);

        // Assert
        var createdResult = Assert.IsType<CreatedAtActionResult>(result.Result);
        Assert.Equal(nameof(GamesController.GetById), createdResult.ActionName);
        Assert.Equal(created.Id, createdResult.RouteValues!["id"]);
        Assert.Same(created, createdResult.Value);
        var response = Assert.IsType<GameResponse>(createdResult.Value);
        Assert.Equal("Shadowrun", response.Name);
    }

    [Fact]
    public async Task Update_OnFound_ReturnsUpdatedItem()
    {
        // Arrange
        var id = Guid.NewGuid();
        var request = new UpdateGameRequest { Name = "Updated" };
        var updated = new GameResponse { Id = id, Name = "Updated" };
        _service.UpdateAsync(id, request, Arg.Any<CancellationToken>()).Returns(updated);

        // Act
        var result = await sut.Update(id, request, default);

        // Assert
        Assert.Equal("Updated", result.Value!.Name);
    }

    [Fact]
    public async Task Update_OnNotFound_ReturnsNotFound()
    {
        // Arrange
        _service.UpdateAsync(Arg.Any<Guid>(), Arg.Any<UpdateGameRequest>(), Arg.Any<CancellationToken>())
            .Returns((GameResponse?)null);

        // Act
        var result = await sut.Update(Guid.NewGuid(), new UpdateGameRequest { Name = "X" }, default);

        // Assert
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Theory]
    [InlineData(" Rules/Print +?#& Україна ")]
    public async Task AddTag_OnSuccess_ReturnsCreatedAtTagResource(string value)
    {
        // Arrange
        var id = Guid.NewGuid();
        var request = new GameTagRequest { Value = value };

        // Act
        var result = await sut.AddTag(id, request, CancellationToken.None);

        // Assert
        var created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(nameof(GamesController.RemoveTag), created.ActionName);
        Assert.Equal(id, created.RouteValues!["id"]);
        Assert.Equal(value, created.RouteValues["value"]);
        Assert.Null(created.Value);
        await _service.Received(1).AddTagAsync(id, request, CancellationToken.None);
    }

    [Fact]
    public async Task RemoveTag_OnSuccess_ReturnsNoContentAndForwardsArguments()
    {
        // Arrange
        var id = Guid.NewGuid();
        var request = new GameTagRequest { Value = " Rules/Print +?#& Україна " };
        using var cancellation = new CancellationTokenSource();

        // Act
        var result = await sut.RemoveTag(id, request, cancellation.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _service.Received(1).RemoveTagAsync(id, request, cancellation.Token);
    }

    [Fact]
    public async Task Delete_OnSuccess_ReturnsNoContent()
    {
        // Arrange
        var id = Guid.NewGuid();
        _service.DeleteAsync(id, Arg.Any<CancellationToken>()).Returns(true);

        // Act
        var result = await sut.Delete(id, default);

        // Assert
        Assert.IsType<NoContentResult>(result);
    }

    [Fact]
    public async Task Delete_OnNotFound_ReturnsNotFound()
    {
        // Arrange
        _service.DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);

        // Act
        var result = await sut.Delete(Guid.NewGuid(), default);

        // Assert
        Assert.IsType<NotFoundResult>(result);
    }

    [Theory]
    [InlineData(true, typeof(NoContentResult))]
    [InlineData(false, typeof(NotFoundResult))]
    public async Task Restore_OnServiceResult_ReturnsExpectedResponse(bool restored, Type responseType)
    {
        var id = Guid.NewGuid();
        _service.RestoreAsync(id, Arg.Any<CancellationToken>()).Returns(restored);

        var result = await sut.Restore(id, default);

        Assert.IsType(responseType, result);
    }
}
