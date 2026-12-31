using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Notifications;

public class MarkNotificationsAsSeenRequest
{
    [Required, MinLength(1), MaxLength(PagedRequest.MaxPageSize)]
    public IReadOnlyList<long> NotificationIds { get; set; } = default!;
}
