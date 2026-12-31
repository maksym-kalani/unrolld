using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Recaps;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/recaps")]
[Authorize(Policy = AppPolicies.RequireUser)]
public sealed class RecapsController(IRecapService service) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<PagedResponse<UserRecapResponse>>> Query(
        [FromQuery] RecapQueryRequest request, CancellationToken ct) => await service.QueryAsync(request, ct);
}
