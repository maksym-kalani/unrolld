using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/notifications")]
[Authorize(Policy = AppPolicies.RequireUser)]
public class NotificationsController(INotificationsService service) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<PagedResponse<NotificationResponse>>> Query(
        [FromQuery] NotificationQueryRequest request, CancellationToken ct) => await service.QueryAsync(request, ct);

    [HttpGet("unseen-count")]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<UnseenNotificationCountResponse>> CountUnseen(CancellationToken ct) =>
        new UnseenNotificationCountResponse { Count = await service.CountUnseenAsync(ct) };

    [HttpPost("seen")]
    public async Task<IActionResult> MarkAsSeen(MarkNotificationsAsSeenRequest request, CancellationToken ct)
    {
        await service.MarkAsSeenAsync(request, ct);
        return NoContent();
    }
}
