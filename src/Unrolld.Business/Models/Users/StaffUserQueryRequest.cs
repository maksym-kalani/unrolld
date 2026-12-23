using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Users;

public class StaffUserQueryRequest : PagedRequest
{
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Id { get; set; }

    [MaxLength(256)]
    [NoNullByte]
    public string? Search { get; set; }

    [MaxLength(256)]
    [NoNullByte]
    public string? Role { get; set; }

    public bool? IsBanned { get; set; }
    public bool? IsDeleted { get; set; }
}
