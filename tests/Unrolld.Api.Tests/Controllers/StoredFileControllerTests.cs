using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public sealed class StoredFileControllerTests
{
    private readonly IStoredFileService files = Substitute.For<IStoredFileService>();
    private readonly StoredFileController sut;

    public StoredFileControllerTests()
    {
        sut = new StoredFileController(files)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
    }

    [Fact]
    public async Task Download_OnMissingFile_ReturnsNotFoundWithoutChangingCacheHeaders()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var id = Guid.NewGuid();
        files.OpenAsync(id, cancellation.Token).Returns(((string, string?, Stream)?)null);
        sut.Response.Headers.CacheControl = "existing";
        sut.Response.Headers.Vary = "Accept-Encoding";

        // Act
        var result = await sut.Download(id, cancellation.Token);

        // Assert
        Assert.IsType<NotFoundResult>(result);
        Assert.Equal("existing", sut.Response.Headers.CacheControl.ToString());
        Assert.Equal("Accept-Encoding", sut.Response.Headers.Vary.ToString());
        await files.Received(1).OpenAsync(id, cancellation.Token);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("reference.pdf")]
    public async Task Download_OnFoundFile_ReturnsOpenStreamAndPrivateCacheHeaders(string? downloadName)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        using var content = new MemoryStream([1, 2, 3]);
        var id = Guid.NewGuid();
        files.OpenAsync(id, cancellation.Token).Returns(("application/pdf", downloadName, content));
        sut.Response.Headers.Vary = "Accept-Encoding";

        // Act
        var result = await sut.Download(id, cancellation.Token);

        // Assert
        var download = Assert.IsType<FileStreamResult>(result);
        Assert.Same(content, download.FileStream);
        Assert.True(content.CanRead);
        Assert.Equal("application/pdf", download.ContentType);
        Assert.Equal(downloadName ?? string.Empty, download.FileDownloadName);
        Assert.Equal("private, max-age=3600, must-revalidate", sut.Response.Headers.CacheControl.ToString());
        Assert.Collection(sut.Response.Headers.Vary,
            value => Assert.Equal("Accept-Encoding", value),
            value => Assert.Equal("Authorization", value));
        await files.Received(1).OpenAsync(id, cancellation.Token);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetProfilePicture_OnServiceResult_ForwardsUploadDisposesStreamAndSelectsResult(bool created)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        using var content = new MemoryStream([1, 2, 3]);
        var file = CreateUpload(content);
        var users = Substitute.For<IUsersService>();
        var expected = new StoredFilePictureResponse { Id = Guid.NewGuid() };
        users.SetProfilePictureAsync(file.FileName, file.ContentType, content, cancellation.Token).Returns((expected, created));

        // Act
        var result = await sut.SetProfilePicture(users, file, cancellation.Token);

        // Assert
        AssertWriteResult(result, expected, expected.Id, created);
        Assert.False(content.CanRead);
        file.Received(1).OpenReadStream();
        await users.Received(1).SetProfilePictureAsync(file.FileName, file.ContentType, content, cancellation.Token);
    }

    [Theory]
    [InlineData(StoredFileCatalogPictureSlot.Logo, true)]
    [InlineData(StoredFileCatalogPictureSlot.Artwork, false)]
    public async Task SetCatalogPicture_OnSlot_ForwardsIdAndUploadAndDisposesStream(
        StoredFileCatalogPictureSlot slot, bool created)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        using var content = new MemoryStream([1, 2, 3]);
        var file = CreateUpload(content);
        var games = Substitute.For<IGameService>();
        var id = Guid.NewGuid();
        var expected = new StoredFilePictureResponse { Id = Guid.NewGuid() };
        games.SetCatalogPictureAsync(id, slot, file.FileName, file.ContentType, content, cancellation.Token)
            .Returns((expected, created));

        // Act
        var result = slot == StoredFileCatalogPictureSlot.Logo
            ? await sut.SetLogo(games, id, file, cancellation.Token)
            : await sut.SetArtwork(games, id, file, cancellation.Token);

        // Assert
        AssertWriteResult(result, expected, expected.Id, created);
        Assert.False(content.CanRead);
        file.Received(1).OpenReadStream();
        await games.Received(1).SetCatalogPictureAsync(id, slot, file.FileName, file.ContentType, content, cancellation.Token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriteAttachment_OnAddOrReplace_ForwardsOptionalIdDisposesStreamAndSelectsResult(bool replace)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        using var content = new MemoryStream([1, 2, 3]);
        var file = CreateUpload(content);
        var games = Substitute.For<IGameService>();
        var id = Guid.NewGuid();
        Guid? fileId = replace ? Guid.NewGuid() : null;
        var expected = new StoredFileAttachmentResponse { Id = fileId ?? Guid.NewGuid(), FileName = file.FileName };
        games.WriteAttachmentAsync(id, fileId, file.FileName, file.ContentType, content, cancellation.Token).Returns(expected);

        // Act
        var result = replace
            ? await sut.ReplaceAttachment(games, id, fileId!.Value, file, cancellation.Token)
            : await sut.AddAttachment(games, id, file, cancellation.Token);

        // Assert
        AssertWriteResult(result, expected, expected.Id, !replace);
        Assert.False(content.CanRead);
        file.Received(1).OpenReadStream();
        await games.Received(1).WriteAttachmentAsync(id, fileId, file.FileName, file.ContentType, content, cancellation.Token);
    }

    [Fact]
    public async Task SetProfilePicture_OnWrongFieldName_RejectsBeforeOpeningStreamOrCallingService()
    {
        // Arrange
        using var content = new MemoryStream();
        var file = CreateUpload(content);
        file.Name.Returns("File");
        var users = Substitute.For<IUsersService>();

        // Act
        var exception = await Assert.ThrowsAsync<BusinessValidationException>(() =>
            sut.SetProfilePicture(users, file, CancellationToken.None));

        // Assert
        Assert.Equal(StringConstants.StoredFileSinglePartRequired, exception.Message);
        file.DidNotReceive().OpenReadStream();
        Assert.Empty(users.ReceivedCalls());
        Assert.True(content.CanRead);
    }

    [Theory]
    [InlineData("profile")]
    [InlineData("catalog")]
    [InlineData("attachment")]
    public async Task Upload_OnServiceFailure_DisposesStreamAndPreservesException(string operation)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        using var content = new MemoryStream([1, 2, 3]);
        var file = CreateUpload(content);
        var users = Substitute.For<IUsersService>();
        var games = Substitute.For<IGameService>();
        var id = Guid.NewGuid();
        var exception = new BusinessValidationException("rejected upload");
        users.SetProfilePictureAsync(file.FileName, file.ContentType, content, cancellation.Token)
            .Returns(Task.FromException<(StoredFilePictureResponse, bool)>(exception));
        games.SetCatalogPictureAsync(id, StoredFileCatalogPictureSlot.Logo, file.FileName, file.ContentType, content, cancellation.Token)
            .Returns(Task.FromException<(StoredFilePictureResponse, bool)>(exception));
        games.WriteAttachmentAsync(id, null, file.FileName, file.ContentType, content, cancellation.Token)
            .Returns(Task.FromException<StoredFileAttachmentResponse>(exception));
        Func<Task> invoke = operation switch
        {
            "profile" => () => sut.SetProfilePicture(users, file, cancellation.Token),
            "catalog" => () => sut.SetLogo(games, id, file, cancellation.Token),
            "attachment" => () => sut.AddAttachment(games, id, file, cancellation.Token),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        // Act
        var actual = await Assert.ThrowsAsync<BusinessValidationException>(invoke);

        // Assert
        Assert.Same(exception, actual);
        Assert.False(content.CanRead);
        file.Received(1).OpenReadStream();
    }

    [Fact]
    public async Task RemoveProfilePicture_OnSuccess_ForwardsCancellationAndReturnsNoContent()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var users = Substitute.For<IUsersService>();

        // Act
        var result = await sut.RemoveProfilePicture(users, cancellation.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await users.Received(1).RemoveProfilePictureAsync(cancellation.Token);
    }

    [Theory]
    [InlineData(StoredFileCatalogPictureSlot.Logo)]
    [InlineData(StoredFileCatalogPictureSlot.Artwork)]
    public async Task RemoveCatalogPicture_OnSlot_ForwardsIdAndSlotAndReturnsNoContent(StoredFileCatalogPictureSlot slot)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var games = Substitute.For<IGameService>();
        var id = Guid.NewGuid();

        // Act
        var result = slot == StoredFileCatalogPictureSlot.Logo
            ? await sut.RemoveLogo(games, id, cancellation.Token)
            : await sut.RemoveArtwork(games, id, cancellation.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await games.Received(1).RemoveCatalogPictureAsync(id, slot, cancellation.Token);
    }

    [Fact]
    public async Task RemoveAttachment_OnSuccess_ForwardsBothIdsAndReturnsNoContent()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var games = Substitute.For<IGameService>();
        var id = Guid.NewGuid();
        var fileId = Guid.NewGuid();

        // Act
        var result = await sut.RemoveAttachment(games, id, fileId, cancellation.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await games.Received(1).RemoveAttachmentAsync(id, fileId, cancellation.Token);
    }

    private static IFormFile CreateUpload(Stream content)
    {
        var file = Substitute.For<IFormFile>();
        file.Name.Returns("file");
        file.FileName.Returns("submitted.bin");
        file.ContentType.Returns("application/octet-stream");
        file.OpenReadStream().Returns(content);
        return file;
    }

    private static void AssertWriteResult<T>(ActionResult<T> result, object expected, Guid id, bool created)
    {
        if (created)
        {
            var response = Assert.IsType<CreatedResult>(result.Result);
            Assert.Equal(StatusCodes.Status201Created, response.StatusCode);
            Assert.Equal($"/api/files/{id}", response.Location);
            Assert.Same(expected, response.Value);
        }
        else
        {
            var response = Assert.IsType<OkObjectResult>(result.Result);
            Assert.Equal(StatusCodes.Status200OK, response.StatusCode);
            Assert.Same(expected, response.Value);
        }
    }
}
