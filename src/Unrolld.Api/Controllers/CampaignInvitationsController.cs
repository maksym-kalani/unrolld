using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/users/me")]
[Authorize(Policy = AppPolicies.RequireUser)]
[ResponseCache(NoStore = true)]
public sealed class CampaignInvitationsController(ICampaignService service) : ControllerBase
{
    [HttpGet("invitations")]
    public async Task<ActionResult<PagedResponse<CampaignInvitationResponse>>> Query(
        [FromQuery] CampaignInvitationQueryRequest request, CancellationToken ct) =>
        await service.QueryInvitationsAsync(request, ct);

    [HttpPut("campaign-invitations/{id:guid}/response")]
    public async Task<IActionResult> Respond(Guid id, RespondToCampaignInvitationRequest request, CancellationToken ct)
    {
        await service.RespondToInvitationAsync(id, request, ct);
        return NoContent();
    }
}
