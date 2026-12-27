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

    [HttpGet("unread-count")]
    [ResponseCache(NoStore = true)]
    public async Task<ActionResult<UnreadNotificationCountResponse>> CountUnread(CancellationToken ct) =>
        new UnreadNotificationCountResponse { Count = await service.CountUnreadAsync(ct) };

    [HttpPost("acknowledge")]
    public async Task<IActionResult> Acknowledge(AcknowledgeNotificationsRequest request, CancellationToken ct)
    {
        await service.AcknowledgeAsync(request, ct);
        return NoContent();
    }
}
