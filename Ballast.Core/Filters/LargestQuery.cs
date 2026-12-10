using Ballast.Core.Scanning;

namespace Ballast.Core.Filters;

/// <summary>Count and byte total of the entries matching a filter.</summary>
public readonly record struct FilterTotals(int Count, long Bytes);

/// <summary>
/// Top-N and totals queries over a size tree. Pure, read-only views over the
/// cached tree — never re-scans. Ordering is total size descending with an
/// ordinal name tie-break, matching the Tree tab's sort.
/// </summary>
public static class LargestQuery
{
    /// <summary>Largest matching file nodes, up to <paramref name="count"/> (size desc).</summary>
    public static IReadOnlyList<SizeNode> TopFiles(SizeNode root, int count, NodeFilter filter, DateTimeOffset asOfUtc)
    {
        var matches = new List<SizeNode>();
        Collect(root, isFileOnly: true, filter, asOfUtc, matches);
        return Order(matches, count);
    }

    /// <summary>Largest matching folder nodes (the scanned root itself is excluded), up to <paramref name="count"/>.</summary>
    public static IReadOnlyList<SizeNode> TopFolders(SizeNode root, int count, NodeFilter filter, DateTimeOffset asOfUtc)
    {
        var matches = new List<SizeNode>();
        Collect(root, isFileOnly: false, filter, asOfUtc, matches, excludeSelf: true);
        return Order(matches, count);
    }

    /// <summary>Count and bytes of all matching files in the tree.</summary>
    public static FilterTotals FileTotals(SizeNode root, NodeFilter filter, DateTimeOffset asOfUtc)
    {
        var matches = new List<SizeNode>();
        Collect(root, isFileOnly: true, filter, asOfUtc, matches);
        return new FilterTotals(matches.Count, matches.Sum(n => n.TotalSize));
    }

    /// <summary>Count and total size of all matching folders in the tree.</summary>
    public static FilterTotals FolderTotals(SizeNode root, NodeFilter filter, DateTimeOffset asOfUtc)
    {
        var matches = new List<SizeNode>();
        Collect(root, isFileOnly: false, filter, asOfUtc, matches, excludeSelf: true);
        return new FilterTotals(matches.Count, matches.Sum(n => n.TotalSize));
    }

    private static void Collect(
        SizeNode node,
        bool isFileOnly,
        NodeFilter filter,
        DateTimeOffset asOfUtc,
        List<SizeNode> matches,
        bool excludeSelf = false)
    {
        if (!excludeSelf && node.IsReparsePoint is false)
        {
            var isFile = !node.IsDirectory;
            if (isFile == isFileOnly && filter.Matches(node, asOfUtc))
            {
                matches.Add(node);
            }
        }

        foreach (var child in node.Children)
        {
            Collect(child, isFileOnly, filter, asOfUtc, matches);
        }
    }

    private static IReadOnlyList<SizeNode> Order(List<SizeNode> matches, int count)
    {
        matches.Sort(static (a, b) =>
        {
            var bySize = b.TotalSize.CompareTo(a.TotalSize);
            return bySize != 0 ? bySize : string.CompareOrdinal(a.Name, b.Name);
        });
        return count < matches.Count ? matches.Take(count).ToArray() : matches;
    }
}
