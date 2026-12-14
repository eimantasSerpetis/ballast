using System.IO;
using Ballast.Core.FileSystem;

namespace Ballast.Platform;

/// <summary>
/// Real-filesystem <see cref="IFileSystem"/> for the desktop OS. Read-only surface.
/// Reparse points (junctions, symlinks) are reported flagged; hidden and system
/// entries are included; access errors are surfaced as statuses, never thrown.
/// </summary>
public sealed class RealFileSystem : IFileSystem
{
    public static RealFileSystem Instance { get; } = new();

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool FileExists(string path) => File.Exists(path);

    public DirectoryReadResult ReadDirectory(string path)
    {
        if (File.Exists(path))
        {
            return DirectoryReadResult.Failure(DirectoryReadStatus.NotADirectory, $"Path is a file, not a directory: {path}");
        }

        try
        {
            var options = new EnumerationOptions
            {
                AttributesToSkip = 0, // include hidden/system; reparse points are flagged, not skipped
                ReturnSpecialDirectories = false,
                IgnoreInaccessible = false, // surface access errors instead of silently skipping
                RecurseSubdirectories = false,
            };

            var entries = new List<FileEntryInfo>();
            foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
            {
                var isDirectory = (info.Attributes & FileAttributes.Directory) != 0;
                var length = info is FileInfo file ? file.Length : 0;
                entries.Add(new FileEntryInfo(
                    FullPath: info.FullName,
                    Name: info.Name,
                    IsDirectory: isDirectory,
                    Length: length,
                    IsReparsePoint: (info.Attributes & FileAttributes.ReparsePoint) != 0,
                    Attributes: info.Attributes,
                    CreatedUtc: info.CreationTimeUtc,
                    ModifiedUtc: info.LastWriteTimeUtc));
            }

            return DirectoryReadResult.Success(entries);
        }
        catch (UnauthorizedAccessException ex)
        {
            return DirectoryReadResult.Failure(DirectoryReadStatus.AccessDenied, ex.Message);
        }
        catch (DirectoryNotFoundException ex)
        {
            return DirectoryReadResult.Failure(DirectoryReadStatus.NotFound, ex.Message);
        }
        catch (IOException ex)
        {
            return DirectoryReadResult.Failure(DirectoryReadStatus.Error, ex.Message);
        }
    }
}
