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
    [TypeFilter(typeof(UserIdQueryFilter), Order = 1)]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<PagedResponse<UserResponse>>> Query([FromQuery] UserQueryRequest request, CancellationToken ct) =>
        await service.QueryAsync(request, ct);

    [HttpGet("{id:long}")]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<UserProfileResponse>> GetProfile(long id, CancellationToken ct)
    {
        var profile = await service.GetProfileAsync(id, ct);
        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpGet("{id:long}/statistics")]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<UserProfileStatisticsResponse>> GetProfileStatistics(long id, CancellationToken ct)
    {
        var statistics = await service.GetProfileStatisticsAsync(id, ct);
        return statistics is null ? NotFound() : Ok(statistics);
    }

    [HttpPut("{id:long}/links")]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<IReadOnlyList<UserProfileLinkResponse>>> ReplaceProfileLinks(long id,
        ReplaceUserProfileLinksRequest request, CancellationToken ct) =>
        Ok(await service.ReplaceProfileLinksAsync(id, request, ct));

    [HttpPost("me/favorites")]
    public async Task<IActionResult> AddFavoriteGame(AddUserFavoriteGameRequest request, CancellationToken ct)
    {
        await service.AddFavoriteGameAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete("me/favorites/{gameId:long}")]
    public async Task<IActionResult> RemoveFavoriteGame(long gameId, CancellationToken ct)
    {
        await service.RemoveFavoriteGameAsync(gameId, ct);
        return NoContent();
    }

    [HttpPost("me/wishlist")]
    public async Task<IActionResult> AddWishlistGame(AddUserWishlistGameRequest request, CancellationToken ct)
    {
        await service.AddWishlistGameAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete("me/wishlist/{gameId:long}")]
    public async Task<IActionResult> RemoveWishlistGame(long gameId, CancellationToken ct)
    {
        await service.RemoveWishlistGameAsync(gameId, ct);
        return NoContent();
    }

    [HttpPost("me/following")]
    public async Task<IActionResult> Follow(FollowUserRequest request, CancellationToken ct)
    {
        await service.FollowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete("me/following/{userId:long}")]
    public async Task<IActionResult> Unfollow(long userId, CancellationToken ct)
    {
        await service.UnfollowAsync(userId, ct);
        return NoContent();
    }

    [HttpGet("staff")]
    [TypeFilter(typeof(UserIdQueryFilter))]
    [ResponseCache(NoStore = true)]
    [Authorize(Policy = AppPolicies.RequireModerator)]
    public async Task<ActionResult<PagedResponse<StaffUserResponse>>> QueryStaff(
        [FromQuery] StaffUserQueryRequest request, CancellationToken ct)
    {
        return await service.QueryStaffAsync(request, ct);
    }

    [HttpDelete("me")]
    public async Task<IActionResult> DeleteSelf(CancellationToken ct)
    {
        await service.DeleteSelfAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:long}")]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}
