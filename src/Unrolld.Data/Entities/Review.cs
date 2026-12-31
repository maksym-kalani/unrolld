namespace Unrolld.Data.Entities;

public class Review
{
    public long Id { get; set; }
    public long GameId { get; set; }
    public Game Game { get; set; } = default!;
    public long AuthorId { get; set; }
    public User Author { get; set; } = default!;
    public int Rating { get; set; }
    public string Text { get; set; } = default!;
    public DateTime CreatedAt { get; set; }
    public uint Version { get; set; }
}
