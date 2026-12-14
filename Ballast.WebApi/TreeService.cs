using Ballast.Core.Platform;
using Ballast.Core.Scanning;

namespace Ballast.WebApi;

/// <summary>
/// Serves one folder level of a scan session's in-memory <see cref="SizeNode"/> tree.
/// The browser never receives the whole tree. Sorting mirrors the App's Tree tab
/// (decision 30): size descending, ordinal name tie-break. Children carry a
/// protected flag so the UI can show the lock glyph and refuse queueing (Brief §6).
/// </summary>
public sealed class TreeService(IReadOnlyList<string> protectedPaths)
{
    /// <summary>Returns the folder level for <paramref name="path"/> ("" or "/" = scan root), or null when unknown.</summary>
    public Dtos.ChildrenDto? GetChildren(ScanResult? result, string path)
    {
        if (result is null)
        {
            return null;
        }

        var node = FindNode(result.Root, path);
        if (node is null || !node.IsDirectory)
        {
            return null;
        }

        var children = node.Children
            .OrderByDescending(c => c.TotalSize)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => ToDto(c))
            .ToList();

        return new Dtos.ChildrenDto(
            Path: node.FullPath,
            TotalSize: node.TotalSize,
            IsComplete: node.IsComplete,
            Children: children);
    }

    private Dtos.NodeDto ToDto(SizeNode node) => new(
        Name: node.Name,
        Path: node.FullPath,
        IsDirectory: node.IsDirectory,
        IsReparsePoint: node.IsReparsePoint,
        FileSize: node.FileSize,
        TotalSize: node.TotalSize,
        IsComplete: node.IsComplete,
        HasErrors: node.HasErrors,
        ModifiedUtc: node.ModifiedUtc,
        IsProtected: ProtectedPathCheck.IsProtected(node.FullPath, protectedPaths));

    /// <summary>Walks from the root matching path segments case-insensitively (Windows paths).</summary>
    private static SizeNode? FindNode(SizeNode root, string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path is "/" or "\\")
        {
            return root;
        }

        var current = root;
        var target = path.TrimEnd('\\', '/');
        // Absolute paths (as served in NodeDto.Path) must resolve against the scan root:
        // strip the root prefix, then match the remaining segments.
        var rootPath = root.FullPath.TrimEnd('\\', '/');
        if (target.Equals(rootPath, StringComparison.OrdinalIgnoreCase))
        {
            return root;
        }

        if (target.StartsWith(rootPath + "\\", StringComparison.OrdinalIgnoreCase))
        {
            target = target[(rootPath.Length + 1)..];
        }

        foreach (var segment in target.Split('\\', '/'))
        {
            if (segment.Length == 0)
            {
                continue;
            }

            var next = current.Children.FirstOrDefault(
                c => string.Equals(c.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (next is null)
            {
                return null;
            }

            current = next;
        }

        return current;
    }
}
