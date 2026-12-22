namespace Unrolld.Business.Models.Bans;

public class UserBanResponse
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string UserEmail { get; set; } = string.Empty;
    public string? UserName { get; set; }
    public string? BannedByUserId { get; set; }
    public string? BannedByUserName { get; set; }
    public string? UnbannedByUserId { get; set; }
    public string? UnbannedByUserName { get; set; }
    public DateTime BannedAt { get; set; }
    public DateTime? BannedUntil { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? BannedByEmail { get; set; }
    public DateTime? UnbannedAt { get; set; }
    public string? UnbannedByEmail { get; set; }
    public string? UnbanReason { get; set; }
    public bool IsActive { get; set; }
}
