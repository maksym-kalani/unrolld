using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Notifications;

public class NotificationQueryRequest
{
    public const string Unseen = "unseen";
    public const string All = "all";

    [Range(1, int.MaxValue)]
    public int Page { get; set; } = 1;

    [Range(1, PagedRequest.MaxPageSize)]
    public int PageSize { get; set; } = PagedRequest.DefaultPageSize;

    [Required, AllowedValues(Unseen, All)]
    public string Filter { get; set; } = Unseen;
}
