using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Bans;

public class BanUserRequest
{
    [Required]
    [Range(1, long.MaxValue)]
    public long UserId { get; set; }

    [Required, MaxLength(500)]
    [NoNullByte]
    public string Reason { get; set; } = string.Empty;

    public DateTime? BannedUntil { get; set; }
}
