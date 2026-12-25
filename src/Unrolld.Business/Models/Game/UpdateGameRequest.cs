using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Game;

public class UpdateGameRequest
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Name { get; set; } = default!;

    [MaxLength(5000)]
    [NoNullByte]
    public string? Description { get; set; }

    public IReadOnlyList<GameLinkRequest?>? Links { get; set; }
}
