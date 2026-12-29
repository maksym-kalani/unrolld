namespace Unrolld.Data.Entities;

public sealed class GameTag
{
    public long Id { get; set; }
    public long GameId { get; set; }
    public Game Game { get; set; } = default!;
    public string Value { get; set; } = default!;
}
