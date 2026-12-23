namespace Unrolld.Data.Entities;

public class StoredFile
{
    public Guid Id { get; set; }
    public StoredFileKind Kind { get; set; }
    public Guid? GameSystemId { get; set; }
    public string UploaderId { get; set; } = default!;
    public Guid BlobKey { get; set; }
    public string FileName { get; set; } = default!;
    public string MediaType { get; set; } = default!;
    public long Size { get; set; }
    public DateTime CreatedAt { get; set; }
}
