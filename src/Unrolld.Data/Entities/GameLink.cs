namespace Unrolld.Data.Entities;

public class GameLink
{
    public long Id { get; set; }
    public long GameId { get; set; }
    public Game Game { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string Url { get; set; } = default!;
}
