using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Users;

public sealed class FollowUserRequest
{
    [Required, NoNullByte]
    public string UserId { get; set; } = default!;
}
