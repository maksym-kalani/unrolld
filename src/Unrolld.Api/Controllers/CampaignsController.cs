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
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<CampaignResponse>>> Query(
        [FromQuery] CampaignQueryRequest request, CancellationToken ct) => await service.QueryAsync(request, ct);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CampaignDetailResponse>> GetById(Guid id, CancellationToken ct)
    {
        var campaign = await service.GetByIdAsync(id, ct);
        return campaign is null ? NotFound() : campaign;
    }
}
