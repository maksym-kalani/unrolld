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

    [HttpPost("{id:long}/invitations")]
    public async Task<IActionResult> Invite(long id, SendCampaignInvitationRequest request, CancellationToken ct)
    {
        await service.SendInvitationAsync(id, request, ct);
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete("{id:long}/participation")]
    public async Task<IActionResult> Leave(long id, CancellationToken ct)
    {
        await service.LeaveAsync(id, ct);
        return NoContent();
    }

    [HttpDelete("{id:long}/participants/{userId:long}")]
    public async Task<IActionResult> RemoveParticipant(long id, long userId, CancellationToken ct)
    {
        await service.RemoveParticipantAsync(id, userId, ct);
        return NoContent();
    }

    [HttpPut("{id:long}/master")]
    public async Task<IActionResult> TransferMaster(long id, TransferCampaignMasterRequest request, CancellationToken ct)
    {
        await service.TransferMasterAsync(id, request, ct);
        return NoContent();
    }

    [HttpPut("{id:long}/status")]
    public async Task<ActionResult<CampaignResponse>> UpdateStatus(long id, UpdateCampaignStatusRequest request,
        CancellationToken ct) => await service.UpdateStatusAsync(id, request, ct);

    [HttpPut("{id:long}/schedule")]
    public async Task<ActionResult<CampaignResponse>> UpdateSchedule(long id, UpdateCampaignScheduleRequest request,
        CancellationToken ct) => await service.UpdateScheduleAsync(id, request, ct);

    [HttpPost("{id:long}/convert-to-recurring")]
    public async Task<ActionResult<CampaignResponse>> ConvertToRecurring(long id, ConvertCampaignToRecurringRequest request,
        CancellationToken ct) => await service.ConvertToRecurringAsync(id, request, ct);

    [HttpGet]
    public async Task<ActionResult<PagedResponse<CampaignResponse>>> Query(
        [FromQuery] CampaignQueryRequest request, CancellationToken ct) => await service.QueryAsync(request, ct);

    [HttpGet("{id:long}/characters")]
    public async Task<ActionResult<PagedResponse<CampaignCharacterResponse>>> QueryCharacters(long id,
        [FromQuery] CampaignCharacterQueryRequest request, CancellationToken ct) =>
        await service.QueryCharactersAsync(id, request, ct);

    [HttpGet("{id:long}/characters/{characterId:long}")]
    public async Task<ActionResult<CampaignCharacterResponse>> GetCharacter(long id, long characterId,
        CancellationToken ct) => await service.GetCharacterAsync(id, characterId, ct);

    [HttpPost("{id:long}/characters")]
    public async Task<ActionResult<CampaignCharacterResponse>> CreateCharacter(long id, CreateCampaignCharacterRequest request,
        CancellationToken ct)
    {
        var created = await service.CreateCharacterAsync(id, request, ct);
        return CreatedAtAction(nameof(GetCharacter), new { id, characterId = created.Id }, created);
    }

    [HttpPut("{id:long}/characters/{characterId:long}")]
    public async Task<ActionResult<CampaignCharacterResponse>> UpdateCharacter(long id, long characterId,
        UpdateCampaignCharacterRequest request, CancellationToken ct) =>
        await service.UpdateCharacterAsync(id, characterId, request, ct);

    [HttpDelete("{id:long}/characters/{characterId:long}")]
    public async Task<IActionResult> DeleteCharacter(long id, long characterId, CancellationToken ct)
    {
        await service.DeleteCharacterAsync(id, characterId, ct);
        return NoContent();
    }

    [HttpGet("{id:long}/sessions")]
    public async Task<ActionResult<PagedResponse<CampaignSessionResponse>>> QuerySessions(long id,
        [FromQuery] CampaignSessionQueryRequest request, CancellationToken ct) =>
        await service.QuerySessionsAsync(id, request, ct);

    [HttpPut("{id:long}/sessions/{sessionId:long}/date")]
    public async Task<ActionResult<CampaignSessionResponse>> AssignSessionDate(long id, long sessionId,
        AssignCampaignSessionDateRequest request, CancellationToken ct) =>
        await service.AssignSessionDateAsync(id, sessionId, request, ct);

    [HttpPut("{id:long}/sessions/{sessionId:long}/absences/{userId:long}")]
    public async Task<IActionResult> MarkAbsence(long id, long sessionId, long userId, CancellationToken ct)
    {
        await service.SetSessionAbsenceAsync(id, sessionId, userId, true, ct);
        return NoContent();
    }

    [HttpDelete("{id:long}/sessions/{sessionId:long}/absences/{userId:long}")]
    public async Task<IActionResult> ClearAbsence(long id, long sessionId, long userId, CancellationToken ct)
    {
        await service.SetSessionAbsenceAsync(id, sessionId, userId, false, ct);
        return NoContent();
    }

    [HttpPut("{id:long}/sessions/{sessionId:long}/cancellation")]
    public async Task<ActionResult<CampaignSessionResponse>> CancelSession(long id, long sessionId, CancellationToken ct) =>
        await service.SetSessionCancellationAsync(id, sessionId, true, ct);

    [HttpDelete("{id:long}/sessions/{sessionId:long}/cancellation")]
    public async Task<ActionResult<CampaignSessionResponse>> UndoSessionCancellation(long id, long sessionId,
        CancellationToken ct) =>
        await service.SetSessionCancellationAsync(id, sessionId, false, ct);

    [HttpDelete("{id:long}/sessions/{sessionId:long}")]
    public async Task<IActionResult> DeleteSession(long id, long sessionId, CancellationToken ct)
    {
        await service.DeleteSessionAsync(id, sessionId, ct);
        return NoContent();
    }

    [HttpGet("{id:long}/history")]
    public async Task<ActionResult<PagedResponse<CampaignHistoryItem>>> GetHistory(long id,
        [FromQuery] CampaignHistoryQueryRequest request, CancellationToken ct)
    {
        var history = await service.GetHistoryAsync(id, request, ct);
        return history is null ? NotFound() : history;
    }
}
