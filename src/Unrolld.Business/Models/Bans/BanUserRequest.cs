using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Bans;

public class BanUserRequest
{
    [Required]
    [NoNullByte]
    public string UserId { get; set; } = string.Empty;

    [Required, MaxLength(500)]
    [NoNullByte]
    public string Reason { get; set; } = string.Empty;

    public DateTime? BannedUntil { get; set; }
}
