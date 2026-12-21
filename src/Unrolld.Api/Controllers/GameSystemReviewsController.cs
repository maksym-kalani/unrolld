using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystemReview;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/game-systems/{gameSystemId:guid}/reviews")]
[Authorize(Policy = AppPolicies.RequireUser)]
public class GameSystemReviewsController(IGameSystemReviewService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResponse<GameSystemReviewResponse>>> Query(Guid gameSystemId,
        [FromQuery] GameSystemReviewQueryRequest request, CancellationToken ct) =>
        await service.QueryAsync(gameSystemId, request, ct);

    [HttpPost]
    public async Task<ActionResult<GameSystemReviewResponse>> Create(Guid gameSystemId,
        CreateGameSystemReviewRequest request, CancellationToken ct)
    {
        var review = await service.CreateAsync(gameSystemId, request, ct);
        return Created($"/api/game-systems/{gameSystemId}/reviews/{review.Id}", review);
    }

    [HttpPut("{reviewId:guid}")]
    public async Task<ActionResult<GameSystemReviewResponse>> Update(Guid gameSystemId, Guid reviewId,
        UpdateGameSystemReviewRequest request, CancellationToken ct) =>
        await service.UpdateAsync(gameSystemId, reviewId, request, ct);

    [HttpDelete("{reviewId:guid}")]
    public async Task<IActionResult> Delete(Guid gameSystemId, Guid reviewId, CancellationToken ct)
    {
        await service.DeleteAsync(gameSystemId, reviewId, ct);
        return NoContent();
    }
}
