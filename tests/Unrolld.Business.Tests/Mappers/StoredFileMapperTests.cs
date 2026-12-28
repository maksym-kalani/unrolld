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
        var gameId = Guid.NewGuid();
        var before = DateTime.UtcNow;

        var result = content.ToEntity(StoredFileKind.Attachment, "uploader", gameId);

        Assert.NotEqual(Guid.Empty, result.Id);
        Assert.InRange(result.CreatedAt, before, DateTime.UtcNow);
        Assert.Equal(StoredFileKind.Attachment, result.Kind);
        Assert.Equal(gameId, result.GameId);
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
        var parent = original.GameId;
        var content = Content();

        original.ApplyContent(content, "replacement");

        Assert.Equal(id, original.Id);
        Assert.Equal(createdAt, original.CreatedAt);
        Assert.Equal(parent, original.GameId);
        Assert.Equal(StoredFileKind.Attachment, original.Kind);
        Assert.Equal("replacement", original.UploaderId);
        Assert.Equal(content.BlobKey, original.BlobKey);
        Assert.Equal(content.FileName, original.FileName);
        Assert.Equal(content.MediaType, original.MediaType);
        Assert.Equal(content.Size, original.Size);
    }

    [Fact]
    public void ToEntity_OnPictureWithoutGame_LeavesParentUnset()
    {
        // Arrange
        var content = Content();

        // Act
        var result = content.ToEntity(StoredFileKind.Picture, "uploader");

        // Assert
        Assert.Equal(StoredFileKind.Picture, result.Kind);
        Assert.Null(result.GameId);
        Assert.Equal(content.BlobKey, result.BlobKey);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToAttachmentResponse_OnEntityOrFields_MapsMetadataAndLowercaseExtension(bool fieldsOnly)
    {
        // Arrange
        var file = new StoredFile
        {
            Id = Guid.NewGuid(),
            FileName = "Rules.PDF",
            Size = 42,
            UploaderId = "uploader",
        };

        // Act
        var result = fieldsOnly
            ? StoredFileMapper.ToAttachmentResponse(file.Id, file.FileName, file.Size, null)
            : file.ToAttachmentResponse();

        // Assert
        Assert.Equal(file.Id, result.Id);
        Assert.Equal(file.FileName, result.FileName);
        Assert.Equal(file.Size, result.Size);
        Assert.Equal(".pdf", result.Extension);
        Assert.Equal(fieldsOnly ? null : file.UploaderId, result.UploaderId);
    }

    private static StoredFileContent Content() => new()
    {
        BlobKey = Guid.NewGuid(),
        FileName = "file.pdf",
        MediaType = "application/pdf",
        Size = 123,
    };
}
