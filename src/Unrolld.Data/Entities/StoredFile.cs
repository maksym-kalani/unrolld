namespace Unrolld.Data.Entities;

public class StoredFile
{
    public long Id { get; set; }
    public StoredFileKind Kind { get; set; }
    public long? GameId { get; set; }
    public long UploaderId { get; set; }
    public Guid BlobKey { get; set; }
    public string FileName { get; set; } = default!;
    public string MediaType { get; set; } = default!;
    public long Size { get; set; }
    public DateTime CreatedAt { get; set; }
}
