using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public class UserRolesControllerTests
{
    private readonly IAuthService authService = Substitute.For<IAuthService>();
    private readonly UserRolesController sut;

    public UserRolesControllerTests()
    {
        sut = new UserRolesController(authService);
    }

    [Fact]
    public async Task AssignRole_OnNewMembership_ReturnsCreatedAtMembership()
    {
        // Arrange
        var request = new AssignRoleRequest { UserId = "user-1", Role = AppRoles.Admin };
        authService.AssignRoleAsync(request).Returns(true);

        // Act
        var result = await sut.AssignRole(request);

        // Assert
        var created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(nameof(UserRolesController.AssignRole), created.ActionName);
        Assert.Equal(request.UserId, created.RouteValues!["userId"]);
        Assert.Equal(request.Role, created.RouteValues["role"]);
        Assert.Null(created.Value);
        await authService.Received(1).AssignRoleAsync(request);
    }

    [Fact]
    public async Task AssignRole_OnExistingMembership_ReturnsNoContent()
    {
        // Arrange
        var request = new AssignRoleRequest { UserId = "user-1", Role = AppRoles.Admin };
        authService.AssignRoleAsync(request).Returns(false);

        // Act
        var result = await sut.AssignRole(request);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await authService.Received(1).AssignRoleAsync(request);
    }
}
