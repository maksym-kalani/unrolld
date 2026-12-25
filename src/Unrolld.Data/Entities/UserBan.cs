namespace Unrolld.Data.Entities;

public class UserBan
{
    public Guid Id { get; set; }

    public string UserId { get; set; } = string.Empty;
    public User User { get; set; } = null!;

    public DateTime BannedAt { get; set; }
    public DateTime? BannedUntil { get; set; }
    public string Reason { get; set; } = string.Empty;

    public string? BannedByUserId { get; set; }
    public User? BannedByUser { get; set; }

    public DateTime? UnbannedAt { get; set; }
    public string? UnbannedByUserId { get; set; }
    public User? UnbannedByUser { get; set; }
    public string? UnbanReason { get; set; }

    public bool IsActive =>
        UnbannedAt is null && (BannedUntil is null || BannedUntil > DateTime.UtcNow);
}
