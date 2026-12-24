using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Unrolld.Business.Configuration;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class StoredFileServiceTests
{
    [Fact]
    public async Task Stage_OnValidPicture_PublishesVerifiedBytesWithoutDatabaseWrites()
    {
        var root = Path.GetTempPath();
        var bytes = Picture();
        using var content = new MemoryStream(bytes);
        using var output = new MemoryStream();
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.CreateNew(Arg.Any<string>()).Returns(output);
        fileSystem.OpenRead(Arg.Any<string>()).Returns(_ => new MemoryStream(output.ToArray()));
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = root }),
            NullLogger<StoredFileService>.Instance);

        var result = await sut.StageAsync(StoredFileKind.Picture, bytes.Length, "../picture.PNG", "IMAGE/PNG", content);

        Assert.NotEqual(Guid.Empty, result.BlobKey);
        Assert.Equal("picture.PNG", result.FileName);
        Assert.Equal("image/png", result.MediaType);
        Assert.Equal(bytes.Length, result.Size);
        Assert.Equal(bytes, output.ToArray());
        var stagedPath = Path.Combine(root, $".{result.BlobKey:N}.staging");
        Received.InOrder(() =>
        {
            fileSystem.CreateNew(stagedPath);
            fileSystem.FlushToDiskAsync(output, CancellationToken.None);
            fileSystem.OpenRead(stagedPath);
            fileSystem.Move(stagedPath, Path.Combine(root, result.BlobKey.ToString("N")));
        });
        fileSystem.DidNotReceive().Delete(Arg.Any<string>());
        await db.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("oversize")]
    [InlineData("malformed")]
    public async Task Stage_OnInvalidContent_RemovesStagingWithoutPublishing(string failure)
    {
        var bytes = failure switch { "empty" => [], "malformed" => new byte[20], _ => Picture() };
        using var content = new MemoryStream(bytes);
        using var output = new MemoryStream();
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.CreateNew(Arg.Any<string>()).Returns(output);
        fileSystem.OpenRead(Arg.Any<string>()).Returns(_ => new MemoryStream(output.ToArray()));
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = Path.GetTempPath() }),
            NullLogger<StoredFileService>.Instance);

        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.StageAsync(StoredFileKind.Picture,
            failure == "oversize" ? bytes.Length - 1 : bytes.Length, "picture.png", "image/png", content));

        fileSystem.Received(1).Delete(Arg.Is<string>(path => path.EndsWith(".staging", StringComparison.Ordinal)));
        fileSystem.DidNotReceive().Move(Arg.Any<string>(), Arg.Any<string>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stage_OnFlushFailureOrCancellation_RemovesStagingAndPreservesException(bool cancelled)
    {
        using var content = new MemoryStream(Picture());
        using var output = new MemoryStream();
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.CreateNew(Arg.Any<string>()).Returns(output);
        Exception failure = cancelled ? new OperationCanceledException() : new IOException();
        fileSystem.FlushToDiskAsync(output, Arg.Any<CancellationToken>()).Returns(Task.FromException(failure));
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = Path.GetTempPath() }),
            NullLogger<StoredFileService>.Instance);

        var result = await Record.ExceptionAsync(() => sut.StageAsync(StoredFileKind.Picture, 1024,
            "picture.png", "image/png", content));

        Assert.Same(failure, result);
        fileSystem.Received(1).Delete(Arg.Is<string>(path => path.EndsWith(".staging", StringComparison.Ordinal)));
        fileSystem.DidNotReceive().Move(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public void CleanUpBlob_OnFileSystemFailure_DoesNotThrow()
    {
        // Arrange
        var root = Path.GetTempPath();
        var key = Guid.NewGuid();
        var path = Path.Combine(root, key.ToString("N"));
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.When(files => files.Delete(path)).Do(_ => throw new IOException());
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = root }),
            NullLogger<StoredFileService>.Instance);

        // Act
        sut.CleanUpBlob(key, Guid.NewGuid());

        // Assert
        fileSystem.Received(1).Delete(path);
    }

    private static byte[] Picture() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABAQMAAAAl21bKAAAAA1BMVEX/AAAZ4gk3AAAACklEQVQI12NgAAAAAgAB4iG8MwAAAABJRU5ErkJggg==");
}
