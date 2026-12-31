namespace Unrolld.Data.Entities;

/// <summary>
/// Represents a record that can be deleted and restored without removing its row.
/// </summary>
public interface ISoftDeletable
{
    /// <summary>
    /// Gets or sets the UTC deletion time, or null when the record is active.
    /// </summary>
    DateTime? DeletedAt { get; set; }
}
