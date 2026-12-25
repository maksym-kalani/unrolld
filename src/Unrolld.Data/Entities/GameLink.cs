namespace Unrolld.Data.Entities;

public class GameLink
{
    public Guid Id { get; set; }
    public Guid GameId { get; set; }
    public Game Game { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string Url { get; set; } = default!;
}
