using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Auth;

public class AssignRoleRequest
{
    [Required]
    [MaxLength(256)]
    [NoNullByte]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    [AllowedValues(AppRoles.Admin, AppRoles.Moderator, AppRoles.User, ErrorMessage = StringConstants.InvalidRoleInput)]
    [NoNullByte]
    public string Role { get; set; } = string.Empty;
}
