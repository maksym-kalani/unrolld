using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Users;

public class UserProfileLinkRequest
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Label { get; set; } = default!;

    [Required]
    [MaxLength(2000)]
    [NoNullByte]
    [Url]
    public string Url { get; set; } = default!;
}
