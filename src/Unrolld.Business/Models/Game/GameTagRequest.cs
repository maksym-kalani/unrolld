using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Game;

public sealed class GameTagRequest
{
    [Required]
    [MaxLength(64)]
    [NoNullByte]
    public string Value { get; set; } = default!;
}
