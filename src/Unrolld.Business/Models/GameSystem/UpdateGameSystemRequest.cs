using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.GameSystem;

public class UpdateGameSystemRequest
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Name { get; set; } = default!;

    [MaxLength(5000)]
    [NoNullByte]
    public string? Description { get; set; }

    [GameSystemLinks]
    public IReadOnlyList<GameSystemLinkRequest?>? Links { get; set; }
}
