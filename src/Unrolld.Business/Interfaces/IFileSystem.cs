namespace Unrolld.Business.Interfaces;

/// <summary>Provides access to files and directories.</summary>
public interface IFileSystem
{
    /// <summary>Checks whether the directory exists.</summary>
    /// <param name="path">The directory path.</param>
    /// <returns>True when the directory exists.</returns>
    bool DirectoryExists(string path);

    /// <summary>Resolves existing symbolic links in the directory path.</summary>
    /// <param name="path">The directory path.</param>
    /// <returns>The resolved absolute path.</returns>
    string ResolveDirectory(string path);

    /// <summary>Checks the group and other write bits on platforms with Unix modes.</summary>
    /// <param name="path">The file or directory path.</param>
    /// <returns>True when a supported mode permits group or other writes.</returns>
    bool HasGroupOrOtherWriteMode(string path);

    /// <summary>Opens a file for reading without preventing its removal.</summary>
    /// <param name="path">The file path.</param>
    /// <returns>The open read stream.</returns>
    Stream OpenRead(string path);

    /// <summary>Creates and opens a new file for exclusive writing.</summary>
    /// <param name="path">The file path.</param>
    /// <returns>The open write stream.</returns>
    Stream CreateNew(string path);

    /// <summary>Flushes a write stream to persistent storage.</summary>
    /// <param name="stream">The stream returned by this file system.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after the flush.</returns>
    Task FlushToDiskAsync(Stream stream, CancellationToken ct);

    /// <summary>Moves a file without replacing an existing destination.</summary>
    /// <param name="source">The current path.</param>
    /// <param name="destination">The new path.</param>
    void Move(string source, string destination);

    /// <summary>Deletes a file if it exists.</summary>
    /// <param name="path">The file path.</param>
    void Delete(string path);
}
