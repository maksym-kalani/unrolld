using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Bans;

public class UnbanUserRequest
{
    [Required]
    [NoNullByte]
    public string UserId { get; set; } = string.Empty;

    [MaxLength(500)]
    [NoNullByte]
    public string? UnbanReason { get; set; }
}
