using System.ComponentModel.DataAnnotations;

namespace Unrolld.Data.Entities;

public class Game : ISoftDeletable
{
    public long Id { get; set; }

    [MaxLength(200)]
    public string Name { get; set; } = default!;
    [MaxLength(5000)]
    public string? Description { get; set; }

    public ICollection<GameLink> Links { get; set; } = [];
    public ICollection<GameTag> Tags { get; set; } = [];

    public long? LogoId { get; set; }
    public long? ArtworkId { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public DateTime? DeletedAt { get; set; }
}
