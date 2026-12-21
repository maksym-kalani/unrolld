namespace Unrolld.Data.Entities;

public class GameSystemReview
{
    public Guid Id { get; set; }
    public Guid GameSystemId { get; set; }
    public GameSystem GameSystem { get; set; } = default!;
    public string AuthorId { get; set; } = default!;
    public AppUser Author { get; set; } = default!;
    public int Rating { get; set; }
    public string Text { get; set; } = default!;
    public DateTime CreatedAt { get; set; }
    public uint Version { get; set; }
}
