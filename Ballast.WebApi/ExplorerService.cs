using Ballast.Core.FileSystem;

namespace Ballast.WebApi;

/// <summary>
/// Arbitrary-path folder listing for the explorer view (decision 58): one non-recursive
/// enumeration of the target folder, direct-child quick stats from that same enumeration,
/// reparse rows flagged, and unreadable (access-denied) child directories surfaced as stub
/// rows — visible, but with no details. Never throws for missing/denied content: unknown
/// paths return null (HTTP 404), anything else becomes a well-formed response. Enumeration
/// aborts on client disconnect via the cancellation token.
/// </summary>
public sealed class ExplorerService(IFileSystem fileSystem)
{
    /// <summary>Lists one folder, or null when the path is not an existing directory.</summary>
    public Dtos.ExplorerListDto? List(string path, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var target = Normalize(path);
        if (!fileSystem.DirectoryExists(target))
        {
            return null;
        }

        var read = fileSystem.ReadDirectory(target);
        if (read.Status is DirectoryReadStatus.NotFound or DirectoryReadStatus.NotADirectory)
        {
            return null;
        }

        if (read.Status is DirectoryReadStatus.AccessDenied or DirectoryReadStatus.Error)
        {
            // The folder itself is unreadable: still a valid response (never a 500), with an
            // access-denied marker and no rows. The stub is the folder's own name.
            return new Dtos.ExplorerListDto(
                Path: target,
                Name: NameOf(target),
                AccessDenied: true,
                Stats: new Dtos.ExplorerStatsDto(0, 0, 0),
                Rows: []);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var rows = new List<Dtos.ExplorerRowDto>(read.Entries.Count);
        long fileCount = 0, folderCount = 0, totalSize = 0;
        foreach (var entry in read.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var accessDenied = entry.IsDirectory && IsDenied(entry.FullPath, cancellationToken);
            if (entry.IsDirectory)
            {
                folderCount++;
            }
            else
            {
                fileCount++;
                totalSize += entry.Length;
            }

            rows.Add(new Dtos.ExplorerRowDto(
                Name: entry.Name,
                Path: entry.FullPath,
                IsDir: entry.IsDirectory,
                // A stub row keeps no details; folder sizes are unknown without recursion.
                Size: accessDenied || entry.IsDirectory ? 0 : entry.Length,
                ModifiedUtc: accessDenied ? default : entry.ModifiedUtc,
                IsReparsePoint: entry.IsReparsePoint,
                AccessDenied: accessDenied));
        }

        return new Dtos.ExplorerListDto(
            Path: target,
            Name: NameOf(target),
            AccessDenied: false,
            Stats: new Dtos.ExplorerStatsDto(fileCount, folderCount, totalSize),
            Rows: rows);
    }

    /// <summary>
    /// One cheap non-recursive read per directory child, only to detect "locked" folders for
    /// the UI (e.g. System Volume Information). Read-only; never recurses deeper.
    /// </summary>
    private bool IsDenied(string directoryPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return fileSystem.ReadDirectory(directoryPath).Status == DirectoryReadStatus.AccessDenied;
    }

    /// <summary>Trims trailing separators (a drive root like "C:\" keeps its slash).</summary>
    public static string Normalize(string path)
    {
        var trimmed = path.Trim();
        if (trimmed.Length > 3 && (trimmed.EndsWith('\\') || trimmed.EndsWith('/')))
        {
            trimmed = trimmed.TrimEnd('\\', '/');
        }

        return trimmed;
    }

    private static string NameOf(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var index = trimmed.LastIndexOfAny(['\\', '/']);
        return index < 0 ? trimmed : trimmed[(index + 1)..];
    }
}
