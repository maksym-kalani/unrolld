using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/game-systems")]
[Authorize(Policy = AppPolicies.RequireUser)]
public class GameSystemsController(IGameSystemService service) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<PagedResponse<GameSystemResponse>>> Query([FromQuery] GameSystemQueryRequest request, CancellationToken ct) =>
        await service.QueryAsync(request, ct);

    [HttpGet("{id:guid}")]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<GameSystemDetailResponse>> GetById(Guid id, CancellationToken ct)
    {
        var result = await service.GetByIdAsync(id, ct);
        return result is null ? NotFound() : result;
    }

    [HttpPost]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<GameSystemResponse>> Create(CreateGameSystemRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<GameSystemResponse>> Update(Guid id, UpdateGameSystemRequest request, CancellationToken ct)
    {
        var result = await service.UpdateAsync(id, request, ct);
        return result is null ? NotFound() : result;
    }

    [HttpPost("{id:guid}/tags")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<IActionResult> AddTag(Guid id, GameSystemTagRequest request, CancellationToken ct)
    {
        await service.AddTagAsync(id, request, ct);
        return CreatedAtAction(nameof(RemoveTag), new { id, value = request.Value }, null);
    }

    [HttpDelete("{id:guid}/tags")]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<IActionResult> RemoveTag(Guid id, [FromQuery] GameSystemTagRequest request, CancellationToken ct)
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
