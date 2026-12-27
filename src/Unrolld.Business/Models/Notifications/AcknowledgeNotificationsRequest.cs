using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Notifications;

public class AcknowledgeNotificationsRequest
{
    [Required, MinLength(1), MaxLength(PagedRequest.MaxPageSize)]
    public IReadOnlyList<Guid> NotificationIds { get; set; } = default!;
}
