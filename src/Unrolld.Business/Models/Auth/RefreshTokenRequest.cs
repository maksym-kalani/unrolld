using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Auth;

public class RefreshTokenRequest
{
    [Required]
    [NoNullByte]
    public string RefreshToken { get; set; } = string.Empty;

    [System.Text.Json.Serialization.JsonIgnore]
    [Range(1, long.MaxValue)]
    public long? UserId { get; set; }
}
