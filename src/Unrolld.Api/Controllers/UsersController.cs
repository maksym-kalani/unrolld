using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Policy = AppPolicies.RequireUser)]
public class UsersController(IUsersService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResponse<UserResponse>>> Query([FromQuery] UserQueryRequest request, CancellationToken ct)
    {
        return await service.QueryAsync(request, ct);
    }

    [HttpDelete("me")]
    public async Task<IActionResult> DeleteSelf(CancellationToken ct)
    {
        await service.DeleteSelfAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id}")]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}
