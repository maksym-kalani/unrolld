using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Feed;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/feed")]
[Authorize(Policy = AppPolicies.RequireUser)]
public sealed class FeedController(IFeedService service) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<PagedResponse<FeedItemResponse>>> Query(
        [FromQuery] FeedQueryRequest request, CancellationToken ct) => await service.QueryAsync(request, ct);
}
