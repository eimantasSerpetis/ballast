using System.IO;

namespace Ballast.Core.FileSystem;

/// <summary>
/// A single file-system entry (file or directory) as observed when reading a directory.
/// Reparse points (junctions, symlinks) are flagged and must never be followed by scanners.
/// </summary>
public sealed record FileEntryInfo(
    string FullPath,
    string Name,
    bool IsDirectory,
    long Length,
    bool IsReparsePoint,
    FileAttributes Attributes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset ModifiedUtc);

public enum DirectoryReadStatus
{
    Success,
    NotFound,
    AccessDenied,
    NotADirectory,
    Error,
}

/// <summary>Result of reading one directory's immediate children.</summary>
public sealed record DirectoryReadResult(
    DirectoryReadStatus Status,
    IReadOnlyList<FileEntryInfo> Entries,
    string? ErrorMessage = null)
{
    public static DirectoryReadResult Success(IReadOnlyList<FileEntryInfo> entries) =>
        new(DirectoryReadStatus.Success, entries);

    public static DirectoryReadResult Failure(DirectoryReadStatus status, string message) =>
        new(status, [], message);
}

/// <summary>
/// Read-only filesystem abstraction. All scanning logic in Core depends only on this
/// interface; OS implementations live in Ballast.Platform, in-memory fakes in test projects.
/// No logic outside this abstraction may call System.IO directly (testable-filesystem rule).
/// </summary>
public interface IFileSystem
{
    bool DirectoryExists(string path);

    /// <summary>True when the path names an existing file (not a directory).</summary>
    bool FileExists(string path);

    /// <summary>
    /// Enumerates the immediate children of a directory. Never throws: failures are
    /// reported via <see cref="DirectoryReadStatus"/> so a scan can continue past errors.
    /// </summary>
    DirectoryReadResult ReadDirectory(string path);
}
