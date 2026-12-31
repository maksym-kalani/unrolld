using System.Text.Json.Serialization;

namespace Unrolld.Business.Models.StoredFiles;

public class StoredFileAttachmentResponse
{
    public long Id { get; init; }
    public string FileName { get; init; } = default!;
    public long Size { get; init; }
    public string Extension { get; init; } = default!;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? UploaderId { get; init; }
}
