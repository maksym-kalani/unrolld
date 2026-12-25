using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Api.Filters;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Policy = AppPolicies.RequireUser)]
public class UsersController(IUsersService service) : ControllerBase
{
    [HttpGet]
    [TypeFilter(typeof(OrdinaryUserQueryFilter))]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<PagedResponse<UserResponse>>> Query([FromQuery] UserQueryRequest request, CancellationToken ct) =>
        await service.QueryAsync(request, ct);

    [HttpGet("{id}")]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<UserProfileResponse>> GetProfile(string id, CancellationToken ct)
    {
        var profile = await service.GetProfileAsync(id, ct);
        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpPut("{id}/links")]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<IReadOnlyList<UserProfileLinkResponse>>> ReplaceProfileLinks(string id,
        ReplaceUserProfileLinksRequest request, CancellationToken ct) =>
        Ok(await service.ReplaceProfileLinksAsync(id, request, ct));

    [HttpPost("me/favorites")]
    public async Task<IActionResult> AddFavoriteGameSystem(AddUserFavoriteGameSystemRequest request, CancellationToken ct)
    {
        await service.AddFavoriteGameSystemAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete("me/favorites/{gameSystemId:guid}")]
    public async Task<IActionResult> RemoveFavoriteGameSystem(Guid gameSystemId, CancellationToken ct)
    {
        await service.RemoveFavoriteGameSystemAsync(gameSystemId, ct);
        return NoContent();
    }

    [HttpGet("staff")]
    [ResponseCache(NoStore = true)]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<ActionResult<PagedResponse<StaffUserResponse>>> QueryStaff(
        [FromQuery] StaffUserQueryRequest request, CancellationToken ct)
    {
        return await service.QueryStaffAsync(request, ct);
    }

    [HttpDelete("{id}")]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}
