namespace Unrolld.Data.Entities;

public class UserBan
{
    public Guid Id { get; set; }

    public string? UserId { get; set; }
    public AppUser? User { get; set; }

    public DateTime BannedAt { get; set; }
    public DateTime? BannedUntil { get; set; }
    public string Reason { get; set; } = string.Empty;

    public string? BannedByUserId { get; set; }
    public AppUser? BannedByUser { get; set; }

    public DateTime? UnbannedAt { get; set; }
    public string? UnbannedByUserId { get; set; }
    public AppUser? UnbannedByUser { get; set; }
    public string? UnbanReason { get; set; }

    public bool IsActive =>
        UnbannedAt is null && (BannedUntil is null || BannedUntil > DateTime.UtcNow);
}
