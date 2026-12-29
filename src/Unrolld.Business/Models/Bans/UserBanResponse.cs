namespace Unrolld.Business.Models.Bans;

public class UserBanResponse
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string UserEmail { get; set; } = string.Empty;
    public DateTime BannedAt { get; set; }
    public DateTime? BannedUntil { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? BannedByEmail { get; set; }
    public DateTime? UnbannedAt { get; set; }
    public string? UnbannedByEmail { get; set; }
    public string? UnbanReason { get; set; }
    public bool IsActive { get; set; }
}
