using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Auth;

public class AssignRoleRequest
{
    [Required]
    [Range(1, long.MaxValue)]
    public long UserId { get; set; }

    [Required]
    [MaxLength(256)]
    [AllowedValues(AppRoles.Admin, AppRoles.Moderator, AppRoles.User, ErrorMessage = StringConstants.InvalidRoleInput)]
    [NoNullByte]
    public string Role { get; set; } = string.Empty;
}
