using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public class UsersControllerTests
{
    private readonly IUsersService _service = Substitute.For<IUsersService>();
    private readonly UsersController sut;

    public UsersControllerTests()
    {
        sut = new UsersController(_service)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
    }

    [Fact]
    public async Task Query_OnSuccess_ReturnsServiceEnvelope()
    {
        // Arrange
        var request = new UserQueryRequest { Search = "alice" };
        var expected = new PagedResponse<UserResponse>
        {
            Items = [new() { Id = 21L, UserName = "alice" }],
            Page = 1,
            PageSize = 20,
            TotalCount = 1,
        };
        _service.QueryAsync(request, CancellationToken.None).Returns(expected);

        // Act
        var result = await sut.Query(request, CancellationToken.None);

        // Assert
        Assert.Same(expected, result.Value);
        await _service.Received(1).QueryAsync(request, CancellationToken.None);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetProfile_OnServiceResult_ReturnsProfileOrNotFound(bool found)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var expected = found ? new UserProfileResponse { Id = 21L, UserName = "alice" } : null;
        _service.GetProfileAsync(21L, cancellation.Token).Returns(expected);

        // Act
        var result = await sut.GetProfile(21L, cancellation.Token);

        // Assert
        if (found)
            Assert.Same(expected, Assert.IsType<OkObjectResult>(result.Result).Value);
        else
            Assert.IsType<NotFoundResult>(result.Result);
        await _service.Received(1).GetProfileAsync(21L, cancellation.Token);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetProfileStatistics_OnServiceResult_ReturnsStatisticsOrNotFound(bool found)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var expected = found ? new UserProfileStatisticsResponse { PlayerSessionCount = 2 } : null;
        _service.GetProfileStatisticsAsync(21L, cancellation.Token).Returns(expected);

        // Act
        var result = await sut.GetProfileStatistics(21L, cancellation.Token);

        // Assert
        if (found)
            Assert.Same(expected, Assert.IsType<OkObjectResult>(result.Result).Value);
        else
            Assert.IsType<NotFoundResult>(result.Result);
        await _service.Received(1).GetProfileStatisticsAsync(21L, cancellation.Token);
    }

    [Fact]
    public async Task ReplaceProfileLinks_OnSuccess_ReturnsServiceLinksAndForwardsArguments()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var request = new ReplaceUserProfileLinksRequest
        {
            Links = [new() { Label = "Site", Url = "https://example.com" }]
        };
        IReadOnlyList<UserProfileLinkResponse> expected = [new() { Label = "Site", Url = "https://example.com" }];
        _service.ReplaceProfileLinksAsync(21L, request, cancellation.Token).Returns(expected);

        // Act
        var result = await sut.ReplaceProfileLinks(21L, request, cancellation.Token);

        // Assert
        Assert.Same(expected, Assert.IsType<OkObjectResult>(result.Result).Value);
        await _service.Received(1).ReplaceProfileLinksAsync(21L, request, cancellation.Token);
    }

    [Fact]
    public async Task AddFavoriteGame_OnSuccess_ReturnsCreatedAndForwardsRequest()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var request = new AddUserFavoriteGameRequest { GameId = 248L };

        // Act
        var result = await sut.AddFavoriteGame(request, cancellation.Token);

        // Assert
        Assert.Equal(StatusCodes.Status201Created, Assert.IsType<StatusCodeResult>(result).StatusCode);
        await _service.Received(1).AddFavoriteGameAsync(request, cancellation.Token);
    }

    [Fact]
    public async Task RemoveFavoriteGame_OnSuccess_ReturnsNoContentAndForwardsGameId()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var gameId = 249L;

        // Act
        var result = await sut.RemoveFavoriteGame(gameId, cancellation.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _service.Received(1).RemoveFavoriteGameAsync(gameId, cancellation.Token);
    }

    [Fact]
    public async Task Follow_OnSuccess_ReturnsCreatedAndForwardsRequest()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var request = new FollowUserRequest { UserId = 21L };

        // Act
        var result = await sut.Follow(request, cancellation.Token);

        // Assert
        Assert.Equal(StatusCodes.Status201Created, Assert.IsType<StatusCodeResult>(result).StatusCode);
        await _service.Received(1).FollowAsync(request, cancellation.Token);
    }

    [Fact]
    public async Task Unfollow_OnSuccess_ReturnsNoContentAndForwardsUserId()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();

        // Act
        var result = await sut.Unfollow(21L, cancellation.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _service.Received(1).UnfollowAsync(21L, cancellation.Token);
    }

    [Fact]
    public async Task QueryStaff_OnSuccess_ReturnsServiceEnvelopeAndForwardsArguments()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var request = new StaffUserQueryRequest { Search = "alice" };
        var expected = new PagedResponse<StaffUserResponse>
        {
            Items = [new() { Id = 21L, UserName = "alice" }],
            Page = 1,
            PageSize = 20,
            TotalCount = 1
        };
        _service.QueryStaffAsync(request, cancellation.Token).Returns(expected);

        // Act
        var result = await sut.QueryStaff(request, cancellation.Token);

        // Assert
        Assert.Same(expected, result.Value);
        await _service.Received(1).QueryStaffAsync(request, cancellation.Token);
    }

    [Fact]
    public async Task Delete_OnSuccess_ReturnsNoContentAndForwardsId()
    {
        // Act
        var result = await sut.Delete(21L, CancellationToken.None);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _service.Received(1).DeleteAsync(21L, CancellationToken.None);
    }

}
