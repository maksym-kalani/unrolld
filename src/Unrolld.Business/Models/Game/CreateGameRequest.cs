using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Game;

public class CreateGameRequest
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Name { get; set; } = default!;

    [MaxLength(5000)]
    [NoNullByte]
    public string? Description { get; set; }

    public IReadOnlyList<GameLinkRequest?>? Links { get; set; }
    public string[]? Tags { get; set; }
}
