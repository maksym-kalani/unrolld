using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Users;

public sealed class FollowUserRequest
{
    [Required]
    [Range(1, long.MaxValue)]
    public long UserId { get; set; }
}
