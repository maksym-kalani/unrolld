using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.GameSystem;

public sealed class GameSystemTagRequest
{
    [Required]
    [MaxLength(64)]
    [NoNullByte]
    public string Value { get; set; } = default!;
}
