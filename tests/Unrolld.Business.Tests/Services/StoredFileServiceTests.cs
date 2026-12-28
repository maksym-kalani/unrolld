using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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

    [Theory]
    [InlineData("", "image/png")]
    [InlineData("picture.png", "application/json")]
    public async Task StageAsync_OnInvalidNameOrType_RejectsBeforeFileAccess(string name, string mediaType)
    {
        // Arrange
        var fileSystem = Substitute.For<IFileSystem>();
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = Path.GetTempPath() }), NullLogger<StoredFileService>.Instance);
        using var content = new MemoryStream(Picture());

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.StageAsync(StoredFileKind.Picture, 1024, name, mediaType, content));
        Assert.Empty(fileSystem.ReceivedCalls());
        Assert.Empty(db.ReceivedCalls());
    }

    [Theory]
    [InlineData("create")]
    [InlineData("read")]
    [InlineData("write")]
    [InlineData("verify-open")]
    [InlineData("move")]
    public async Task StageAsync_OnFileDependencyFailure_RemovesStagingAndPreservesException(string failure)
    {
        // Arrange
        var error = new IOException("file-dependency-failure");
        using Stream content = failure == "read" ? new FaultingStream(error) : new MemoryStream(Picture());
        using Stream output = failure == "write" ? new FaultingStream(error) : new MemoryStream();
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.CreateNew(Arg.Any<string>()).Returns(output);
        fileSystem.OpenRead(Arg.Any<string>()).Returns(_ => new MemoryStream(Picture()));
        switch (failure)
        {
            case "create":
                fileSystem.CreateNew(Arg.Any<string>()).Returns(_ => throw error);
                break;
            case "verify-open":
                fileSystem.OpenRead(Arg.Any<string>()).Returns(_ => throw error);
                break;
            case "move":
                fileSystem.When(files => files.Move(Arg.Any<string>(), Arg.Any<string>())).Do(_ => throw error);
                break;
        }
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = Path.GetTempPath() }), NullLogger<StoredFileService>.Instance);

        // Act
        var result = await Record.ExceptionAsync(() => sut.StageAsync(StoredFileKind.Picture, 1024, "picture.png", "image/png", content));

        // Assert
        Assert.Same(error, result);
        fileSystem.Received(1).Delete(Arg.Is<string>(path => path.EndsWith(".staging", StringComparison.Ordinal)));
        fileSystem.Received(failure == "move" ? 1 : 0).Move(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task StageAsync_OnWriteAndCleanupFailures_PreservesOriginalWriteFailure()
    {
        // Arrange
        var error = new IOException("write-failure");
        using var content = new MemoryStream(Picture());
        using var output = new MemoryStream();
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.CreateNew(Arg.Any<string>()).Returns(output);
        fileSystem.FlushToDiskAsync(output, Arg.Any<CancellationToken>()).Returns(Task.FromException(error));
        fileSystem.When(files => files.Delete(Arg.Any<string>())).Do(_ => throw new IOException("cleanup-failure"));
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = Path.GetTempPath() }), NullLogger<StoredFileService>.Instance);

        // Act
        var result = await Record.ExceptionAsync(() => sut.StageAsync(StoredFileKind.Picture, 1024, "picture.png", "image/png", content));

        // Assert
        Assert.Same(error, result);
        fileSystem.Received(1).Delete(Arg.Any<string>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CleanUpBlob_OnHandledFileSystemFailure_LogsOnlyIdentifiersAndErrorType(bool unauthorized)
    {
        // Arrange
        var key = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        var fileSystem = Substitute.For<IFileSystem>();
        var logger = Substitute.For<ILogger<StoredFileService>>();
        Exception error = unauthorized ? new UnauthorizedAccessException("private-path") : new IOException("private-path");
        fileSystem.When(files => files.Delete(Arg.Any<string>())).Do(_ => throw error);
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = Path.GetTempPath() }), logger);

        // Act
        sut.CleanUpBlob(key, fileId);

        // Assert
        var call = Assert.Single(logger.ReceivedCalls(), item => item.GetMethodInfo().Name == nameof(ILogger.Log));
        var arguments = call.GetArguments();
        Assert.Equal(LogLevel.Warning, arguments[0]);
        Assert.Null(arguments[3]);
        var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]);
        Assert.Contains(state, field => field.Key == "BlobKey" && Equals(field.Value, key));
        Assert.Contains(state, field => field.Key == "FileId" && Equals(field.Value, fileId));
        Assert.Contains(state, field => field.Key == "ErrorType" && Equals(field.Value, error.GetType().Name));
        Assert.DoesNotContain("private-path", arguments[2]!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void CleanUpBlob_OnSuccessfulDelete_DoesNotLogFailure()
    {
        // Arrange
        var key = Guid.NewGuid();
        var fileSystem = Substitute.For<IFileSystem>();
        var logger = Substitute.For<ILogger<StoredFileService>>();
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var root = Path.GetTempPath();
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = root }), logger);

        // Act
        sut.CleanUpBlob(key, null);

        // Assert
        fileSystem.Received(1).Delete(Path.Combine(root, key.ToString("N")));
        Assert.Empty(logger.ReceivedCalls());
    }

    [Fact]
    public void CleanUpBlob_OnUnhandledFailure_PropagatesOriginalException()
    {
        // Arrange
        var error = new InvalidOperationException("unexpected-failure");
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.When(files => files.Delete(Arg.Any<string>())).Do(_ => throw error);
        using var db = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var sut = new StoredFileService(db, fileSystem, Options.Create(new StoredFileSettings { RootPath = Path.GetTempPath() }), NullLogger<StoredFileService>.Instance);

        // Act
        var result = Assert.Throws<InvalidOperationException>(() => sut.CleanUpBlob(Guid.NewGuid(), null));

        // Assert
        Assert.Same(error, result);
    }

    private sealed class FaultingStream(Exception error) : MemoryStream
    {
        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(error);

        /// <inheritdoc />
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException(error);
    }

    private static byte[] Picture() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABAQMAAAAl21bKAAAAA1BMVEX/AAAZ4gk3AAAACklEQVQI12NgAAAAAgAB4iG8MwAAAABJRU5ErkJggg==");
}
