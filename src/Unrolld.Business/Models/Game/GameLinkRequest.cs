using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Game;

public class GameLinkRequest
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Name { get; set; } = default!;

    [Required]
    [MaxLength(2000)]
    [NoNullByte]
    [Url]
    public string Url { get; set; } = default!;
}
