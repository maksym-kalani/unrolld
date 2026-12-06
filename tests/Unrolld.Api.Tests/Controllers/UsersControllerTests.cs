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
        sut = new UsersController(_service);
    }

    [Fact]
    public async Task Query_OnSuccess_ReturnsServiceEnvelope()
    {
        // Arrange
        var request = new UserQueryRequest { Search = "alice" };
        var expected = new PagedResponse<UserResponse>
        {
            Items = [new() { Id = "user-1", UserName = "alice" }],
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
        await _service.DidNotReceive().QueryStaffAsync(Arg.Any<StaffUserQueryRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task QueryStaff_OnSuccess_ReturnsStaffServiceEnvelope()
    {
        // Arrange
        var request = new StaffUserQueryRequest { Search = "alice", Role = "Moderator", IsBanned = false };
        var expected = new PagedResponse<StaffUserResponse>
        {
            Items = [new() { Id = "user-1", UserName = "alice", Email = "alice@example.com" }],
            Page = 1,
            PageSize = 20,
            TotalCount = 1,
        };
        _service.QueryStaffAsync(request, CancellationToken.None).Returns(expected);

        // Act
        var result = await sut.QueryStaff(request, CancellationToken.None);

        // Assert
        Assert.Same(expected, result.Value);
        await _service.Received(1).QueryStaffAsync(request, CancellationToken.None);
        await _service.DidNotReceive().QueryAsync(Arg.Any<UserQueryRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delete_OnSuccess_ReturnsNoContentAndForwardsId()
    {
        // Act
        var result = await sut.Delete("user-1", CancellationToken.None);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _service.Received(1).DeleteAsync("user-1", CancellationToken.None);
    }

}
