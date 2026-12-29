using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Users;

public class UserQueryRequest : PagedRequest
{
    [Range(1, long.MaxValue)]
    public long? Id { get; set; }

    [MaxLength(256)]
    [NoNullByte]
    public string? Search { get; set; }

    public bool? Following { get; set; }

    public bool? Followers { get; set; }
}
