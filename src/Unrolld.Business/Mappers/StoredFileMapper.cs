using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

internal static class StoredFileMapper
{
    public static StoredFile ToEntity(this StoredFileContent content, StoredFileKind kind, long uploaderId,
        long? gameId = null)
    {
        var file = new StoredFile
        {
            Kind = kind,
            GameId = gameId,
            CreatedAt = DateTime.UtcNow,
        };
        file.ApplyContent(content, uploaderId);
        return file;
    }

    public static void ApplyContent(this StoredFile file, StoredFileContent content, long uploaderId)
    {
        file.BlobKey = content.BlobKey;
        file.FileName = content.FileName;
        file.MediaType = content.MediaType;
        file.Size = content.Size;
        file.UploaderId = uploaderId;
    }

    public static StoredFileAttachmentResponse ToAttachmentResponse(this StoredFile file) =>
        ToAttachmentResponse(file.Id, file.FileName, file.Size, file.UploaderId);

    public static StoredFileAttachmentResponse ToAttachmentResponse(long id, string fileName, long size, long? uploaderId) => new()
    {
        Id = id,
        FileName = fileName,
        Size = size,
        Extension = Path.GetExtension(fileName).ToLowerInvariant(),
        UploaderId = uploaderId,
    };
}
