using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Users;

public class UserQueryRequest : PagedRequest
{
    [MaxLength(256)]
    [NoNullByte]
    public string? Search { get; set; }
}
