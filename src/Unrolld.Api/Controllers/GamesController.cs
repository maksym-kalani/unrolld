using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Game;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/games")]
[Authorize(Policy = AppPolicies.RequireUser)]
public class GamesController(IGameService service) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<PagedResponse<GameResponse>>> Query([FromQuery] GameQueryRequest request, CancellationToken ct) =>
        await service.QueryAsync(request, ct);

    [HttpGet("{id:guid}")]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<GameDetailResponse>> GetById(Guid id, CancellationToken ct)
    {
        var result = await service.GetByIdAsync(id, ct);
        return result is null ? NotFound() : result;
    }

    [HttpPost]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<GameResponse>> Create(CreateGameRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<GameResponse>> Update(Guid id, UpdateGameRequest request, CancellationToken ct)
    {
        var result = await service.UpdateAsync(id, request, ct);
        return result is null ? NotFound() : result;
    }

    [HttpPost("{id:guid}/tags")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<IActionResult> AddTag(Guid id, GameTagRequest request, CancellationToken ct)
    {
        await service.AddTagAsync(id, request, ct);
        return CreatedAtAction(nameof(RemoveTag), new { id, value = request.Value }, null);
    }

    [HttpDelete("{id:guid}/tags")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<IActionResult> RemoveTag(Guid id, [FromQuery] GameTagRequest request, CancellationToken ct)
    {
        await service.RemoveTagAsync(id, request, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var deleted = await service.DeleteAsync(id, ct);
        return deleted ? NoContent() : NotFound();
    }

    [HttpPost("{id:guid}/restore")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<IActionResult> Restore(Guid id, CancellationToken ct)
    {
        var restored = await service.RestoreAsync(id, ct);
        return restored ? NoContent() : NotFound();
    }
}
