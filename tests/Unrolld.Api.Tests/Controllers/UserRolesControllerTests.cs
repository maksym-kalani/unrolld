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
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var request = new AssignRoleRequest { UserId = 21L, Role = AppRoles.Admin };
        authService.AssignRoleAsync(request, ct).Returns(true);

        // Act
        var result = await sut.AssignRole(request, ct);

        // Assert
        var created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(nameof(UserRolesController.AssignRole), created.ActionName);
        Assert.Equal(request.UserId, created.RouteValues!["userId"]);
        Assert.Equal(request.Role, created.RouteValues["role"]);
        Assert.Null(created.Value);
        await authService.Received(1).AssignRoleAsync(request, ct);
    }

    [Fact]
    public async Task AssignRole_OnExistingMembership_ReturnsNoContent()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var request = new AssignRoleRequest { UserId = 21L, Role = AppRoles.Admin };
        authService.AssignRoleAsync(request, ct).Returns(false);

        // Act
        var result = await sut.AssignRole(request, ct);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await authService.Received(1).AssignRoleAsync(request, ct);
    }
}
