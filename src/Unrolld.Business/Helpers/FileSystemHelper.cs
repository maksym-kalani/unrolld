using Unrolld.Business.Interfaces;

namespace Unrolld.Business.Helpers;

internal sealed class FileSystemHelper : IFileSystem
{
    /// <inheritdoc />
    public bool DirectoryExists(string path) => Directory.Exists(path);

    /// <inheritdoc />
    public string ResolveDirectory(string path) => ResolveDirectory(new DirectoryInfo(path)).FullName;

    /// <inheritdoc />
    public bool HasGroupOrOtherWriteMode(string path) => !OperatingSystem.IsWindows()
        && (File.GetUnixFileMode(path) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0;

    /// <inheritdoc />
    public Stream OpenRead(string path) => new FileStream(path, FileMode.Open, FileAccess.Read,
        FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);

    /// <inheritdoc />
    public Stream CreateNew(string path) => new FileStream(path, FileMode.CreateNew, FileAccess.Write,
        FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.WriteThrough);

    /// <inheritdoc />
    public async Task FlushToDiskAsync(Stream stream, CancellationToken ct)
    {
        await stream.FlushAsync(ct);
        ((FileStream)stream).Flush(true);
    }

    /// <inheritdoc />
    public void Move(string source, string destination) => File.Move(source, destination);

    /// <inheritdoc />
    public void Delete(string path) => File.Delete(path);

    private static DirectoryInfo ResolveDirectory(DirectoryInfo directory)
    {
        if (directory.Parent is not { } parent)
            return directory;
        var resolved = new DirectoryInfo(Path.Combine(ResolveDirectory(parent).FullName, directory.Name));
        return resolved.Exists && resolved.ResolveLinkTarget(true) is DirectoryInfo target
            ? ResolveDirectory(target)
            : resolved;
    }
}
