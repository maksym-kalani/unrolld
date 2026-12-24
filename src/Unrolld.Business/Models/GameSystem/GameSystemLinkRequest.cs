using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.GameSystem;

public class GameSystemLinkRequest
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Name { get; set; } = default!;

    [Required]
    [MaxLength(2000)]
    [NoNullByte]
    [HttpUrl]
    public string Url { get; set; } = default!;
}
