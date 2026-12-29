namespace Unrolld.Data.Entities;

public sealed class PendingEmail
{
    public long Id { get; set; }
    public long RecipientId { get; set; }
    public string ProtectedToken { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime? LastAttemptAt { get; set; }
}
