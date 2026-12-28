using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/campaigns")]
[Authorize(Policy = AppPolicies.RequireUser)]
[ResponseCache(NoStore = true)]
public sealed class CampaignsController(ICampaignService service) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CampaignResponse>> Create(CreateCampaignRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Query), new { id = created.Id }, created);
    }

    [HttpPost("{id:guid}/invitations")]
    public async Task<IActionResult> Invite(Guid id, SendCampaignInvitationRequest request, CancellationToken ct)
    {
        await service.SendInvitationAsync(id, request, ct);
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete("{id:guid}/participation")]
    public async Task<IActionResult> Leave(Guid id, CancellationToken ct)
    {
        await service.LeaveAsync(id, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}/participants/{userId}")]
    public async Task<IActionResult> RemoveParticipant(Guid id, string userId, CancellationToken ct)
    {
        await service.RemoveParticipantAsync(id, userId, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/master")]
    public async Task<IActionResult> TransferMaster(Guid id, TransferCampaignMasterRequest request, CancellationToken ct)
    {
        await service.TransferMasterAsync(id, request, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/status")]
    public async Task<ActionResult<CampaignResponse>> UpdateStatus(Guid id, UpdateCampaignStatusRequest request,
        CancellationToken ct) => await service.UpdateStatusAsync(id, request, ct);

    [HttpGet]
    public async Task<ActionResult<PagedResponse<CampaignResponse>>> Query(
        [FromQuery] CampaignQueryRequest request, CancellationToken ct) => await service.QueryAsync(request, ct);

    [HttpGet("{id:guid}/history")]
    public async Task<ActionResult<PagedResponse<CampaignHistoryItem>>> GetHistory(Guid id,
        [FromQuery] CampaignHistoryQueryRequest request, CancellationToken ct)
    {
        var history = await service.GetHistoryAsync(id, request, ct);
        return history is null ? NotFound() : history;
    }
}
