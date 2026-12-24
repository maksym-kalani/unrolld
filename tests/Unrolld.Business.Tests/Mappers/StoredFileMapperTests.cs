using Unrolld.Business.Mappers;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class StoredFileMapperTests
{
    [Fact]
    public void ToEntity_OnStagedContent_MapsContentAndOwnership()
    {
        var content = Content();
        var systemId = Guid.NewGuid();
        var before = DateTime.UtcNow;

        var result = content.ToEntity(StoredFileKind.Attachment, "uploader", systemId);

        Assert.NotEqual(Guid.Empty, result.Id);
        Assert.InRange(result.CreatedAt, before, DateTime.UtcNow);
        Assert.Equal(StoredFileKind.Attachment, result.Kind);
        Assert.Equal(systemId, result.GameSystemId);
        Assert.Equal("uploader", result.UploaderId);
        Assert.Equal(content.BlobKey, result.BlobKey);
        Assert.Equal(content.FileName, result.FileName);
        Assert.Equal(content.MediaType, result.MediaType);
        Assert.Equal(content.Size, result.Size);
    }

    [Fact]
    public void ApplyContent_OnReplacement_PreservesIdentityAndCreationTime()
    {
        var original = Content().ToEntity(StoredFileKind.Attachment, "previous", Guid.NewGuid());
        var id = original.Id;
        var createdAt = original.CreatedAt;
        var parent = original.GameSystemId;
        var content = Content();

        original.ApplyContent(content, "replacement");

        Assert.Equal(id, original.Id);
        Assert.Equal(createdAt, original.CreatedAt);
        Assert.Equal(parent, original.GameSystemId);
        Assert.Equal(StoredFileKind.Attachment, original.Kind);
        Assert.Equal("replacement", original.UploaderId);
        Assert.Equal(content.BlobKey, original.BlobKey);
        Assert.Equal(content.FileName, original.FileName);
        Assert.Equal(content.MediaType, original.MediaType);
        Assert.Equal(content.Size, original.Size);
    }

    private static StoredFileContent Content() => new()
    {
        BlobKey = Guid.NewGuid(),
        FileName = "file.pdf",
        MediaType = "application/pdf",
        Size = 123,
    };
}
