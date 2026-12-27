using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public class BansControllerTests
{
    private readonly IBansService _service = Substitute.For<IBansService>();
    private readonly BansController sut;

    public BansControllerTests()
    {
        sut = new BansController(_service);
    }

    [Fact]
    public async Task Ban_OnSuccess_ReturnsNoContentAndForwardsRequest()
    {
        // Arrange
        var request = new BanUserRequest { UserId = "user-1", Reason = "bad" };

        // Act
        var result = await sut.Ban(request, CancellationToken.None);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _service.Received(1).BanUserAsync(request, CancellationToken.None);
    }

    [Fact]
    public async Task Unban_OnSuccess_ReturnsNoContentAndForwardsRequest()
    {
        // Arrange
        var request = new UnbanUserRequest { UserId = "user-1", UnbanReason = "appeal" };

        // Act
        var result = await sut.Unban(request, CancellationToken.None);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _service.Received(1).UnbanUserAsync(request, CancellationToken.None);
    }

    [Fact]
    public async Task Query_OnSuccess_ReturnsServiceEnvelope()
    {
        // Arrange
        var request = new BanQueryRequest { UserId = "user-1", ActiveOnly = true };
        var expected = new PagedResponse<UserBanResponse>
        {
            Items = [new() { Id = Guid.NewGuid(), UserId = "user-1", UserEmail = "user@example.com", Reason = "bad" }],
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
}
