using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Unrolld.Business.Configuration;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Services;
using Unrolld.Data;

namespace Unrolld.Business.Tests.Services;

public sealed class StoredFileServiceTests
{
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
}
