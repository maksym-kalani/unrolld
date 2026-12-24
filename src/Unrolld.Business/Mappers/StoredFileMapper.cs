using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

internal static class StoredFileMapper
{
    public static StoredFile ToEntity(this StoredFileContent content, StoredFileKind kind, string uploaderId,
        Guid? gameSystemId = null)
    {
        var file = new StoredFile
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            GameSystemId = gameSystemId,
            CreatedAt = DateTime.UtcNow,
        };
        file.ApplyContent(content, uploaderId);
        return file;
    }

    public static void ApplyContent(this StoredFile file, StoredFileContent content, string uploaderId)
    {
        file.BlobKey = content.BlobKey;
        file.FileName = content.FileName;
        file.MediaType = content.MediaType;
        file.Size = content.Size;
        file.UploaderId = uploaderId;
    }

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
