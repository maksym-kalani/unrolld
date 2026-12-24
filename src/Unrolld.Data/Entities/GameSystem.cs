using System.ComponentModel.DataAnnotations;

namespace Unrolld.Data.Entities;

public class GameSystem : ISoftDeletable
{
    public Guid Id { get; set; }

    [MaxLength(200)]
    public string Name { get; set; } = default!;
    [MaxLength(5000)]
    public string? Description { get; set; }

    public ICollection<GameSystemLink> Links { get; set; } = [];
    public ICollection<GameSystemTag> Tags { get; set; } = [];

    public Guid? LogoId { get; set; }
    public Guid? ArtworkId { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public DateTime? DeletedAt { get; set; }
}
