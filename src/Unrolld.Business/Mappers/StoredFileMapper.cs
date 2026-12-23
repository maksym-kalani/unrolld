using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

internal static class StoredFileMapper
{
    public static StoredFileAttachmentResponse ToAttachmentResponse(this StoredFile file) =>
        ToAttachmentResponse(file.Id, file.FileName, file.Size, file.UploaderId);

    public static StoredFileAttachmentResponse ToAttachmentResponse(Guid id, string fileName, long size, string? uploaderId) => new()
    {
        Id = id,
        FileName = fileName,
        Size = size,
        Extension = Path.GetExtension(fileName).ToLowerInvariant(),
        UploaderId = uploaderId,
    };
}
