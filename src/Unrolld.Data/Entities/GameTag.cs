namespace Unrolld.Data.Entities;

public sealed class GameTag
{
    public Guid Id { get; set; }
    public Guid GameId { get; set; }
    public Game Game { get; set; } = default!;
    public string Value { get; set; } = default!;
}
