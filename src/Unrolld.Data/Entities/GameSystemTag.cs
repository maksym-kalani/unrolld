namespace Unrolld.Data.Entities;

public sealed class GameSystemTag
{
    public Guid Id { get; set; }
    public Guid GameSystemId { get; set; }
    public GameSystem GameSystem { get; set; } = default!;
    public string Value { get; set; } = default!;
}
