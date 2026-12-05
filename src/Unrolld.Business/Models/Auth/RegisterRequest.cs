using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Auth;

public class RegisterRequest
{
    [Required]
    [MaxLength(256)]
    [NoNullByte]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(256)]
    [NoNullByte]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(128, MinimumLength = 8)]
    [NoNullByte]
    public string Password { get; set; } = string.Empty;
}
