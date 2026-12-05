using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Auth;

public class ChangePasswordRequest
{
    [Required]
    [StringLength(128, MinimumLength = 8)]
    [NoNullByte]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required]
    [StringLength(128, MinimumLength = 8)]
    [NoNullByte]
    public string NewPassword { get; set; } = string.Empty;
}
