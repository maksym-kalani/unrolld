using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/users/{userId:long}/roles")]
[Authorize(Policy = AppPolicies.RequireAdmin)]
public class UserRolesController(IAuthService authService) : ControllerBase
{
    [HttpPut("{role}")]
    public async Task<IActionResult> AssignRole([FromRoute] AssignRoleRequest request, CancellationToken ct = default)
    {
        var created = await authService.AssignRoleAsync(request, ct);
        return created
            ? CreatedAtAction(nameof(AssignRole), new { userId = request.UserId, role = request.Role }, null)
            : NoContent();
    }
}
