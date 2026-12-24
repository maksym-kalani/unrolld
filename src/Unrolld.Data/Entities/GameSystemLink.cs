namespace Unrolld.Data.Entities;

public sealed class GameSystemLink
{
    public Guid Id { get; set; }
    public Guid GameSystemId { get; set; }
    public GameSystem GameSystem { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string Url { get; set; } = default!;
}
