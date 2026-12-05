using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.GameSystem;

public class CreateGameSystemRequest
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Name { get; set; } = default!;

    [MaxLength(2000)]
    [NoNullByte]
    public string? Description { get; set; }

    [MaxLength(500)]
    [NoNullByte]
    public string? CoverImageUrl { get; set; }
}
