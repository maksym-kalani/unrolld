using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Bans;

public class UnbanUserRequest
{
    [Required]
    [Range(1, long.MaxValue)]
    public long UserId { get; set; }

    [MaxLength(500)]
    [NoNullByte]
    public string? UnbanReason { get; set; }
}
