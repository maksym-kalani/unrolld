using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Review;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/reviews")]
[Authorize(Policy = AppPolicies.RequireUser)]
public class ReviewsController(IReviewService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResponse<ReviewListItemResponse>>> Query(
        [FromQuery] ReviewQueryRequest request, CancellationToken ct) =>
        await service.QueryAsync(request, ct);

    [HttpPost]
    public async Task<ActionResult<ReviewResponse>> Create(CreateReviewRequest request, CancellationToken ct)
    {
        var review = await service.CreateAsync(request, ct);
        return Created($"/api/reviews/{review.Id}", review);
    }

    [HttpPut("{reviewId:long}")]
    public async Task<ActionResult<ReviewResponse>> Update(long reviewId, UpdateReviewRequest request,
        CancellationToken ct) => await service.UpdateAsync(reviewId, request, ct);

    [HttpDelete("{reviewId:long}")]
    public async Task<IActionResult> Delete(long reviewId, CancellationToken ct)
    {
        await service.DeleteAsync(reviewId, ct);
        return NoContent();
    }
}
