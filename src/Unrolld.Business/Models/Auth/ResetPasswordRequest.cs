using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Auth;

public class ResetPasswordRequest
{
    [Required]
    [EmailAddress]
    [MaxLength(256)]
    [NoNullByte]
    public string Email { get; set; } = string.Empty;

    [Required]
    [NoNullByte]
    public string Token { get; set; } = string.Empty;

    [Required]
    [StringLength(128, MinimumLength = 8)]
    [NoNullByte]
    public string NewPassword { get; set; } = string.Empty;
}
