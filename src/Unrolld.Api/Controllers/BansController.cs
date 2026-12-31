using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/bans")]
[ResponseCache(NoStore = true)]
[Authorize(Policy = AppPolicies.RequireModerator)]
public class BansController(IBansService service) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Ban([FromBody] BanUserRequest request, CancellationToken ct)
    {
        await service.BanUserAsync(request, ct);
        return NoContent();
    }

    [HttpPost("unban")]
    public async Task<IActionResult> Unban([FromBody] UnbanUserRequest request, CancellationToken ct)
    {
        await service.UnbanUserAsync(request, ct);
        return NoContent();
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<UserBanResponse>>> Query([FromQuery] BanQueryRequest request, CancellationToken ct)
    {
        return await service.QueryAsync(request, ct);
    }
}
