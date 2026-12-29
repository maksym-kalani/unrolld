using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Models.Notifications;

public class CreateNotificationRequest
{
    [Required]
    [Range(1, long.MaxValue)]
    public long RecipientId { get; set; }

    [Required, MaxLength(Notification.TitleMaxLength), NoNullByte]
    public string Title { get; set; } = default!;

    [Required, MaxLength(Notification.DescriptionMaxLength), NoNullByte]
    public string Description { get; set; } = default!;

    [EnumDataType(typeof(NotificationKind))]
    public NotificationKind Kind { get; set; }

    [Required]
    public NotificationContext Context { get; set; } = default!;
}
