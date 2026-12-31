namespace Unrolld.Business.Models.StoredFiles;

public sealed class StoredFileContent
{
    public required Guid BlobKey { get; init; }
    public required string FileName { get; init; }
    public required string MediaType { get; init; }
    public required long Size { get; init; }
}
