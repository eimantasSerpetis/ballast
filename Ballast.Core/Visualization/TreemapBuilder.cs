using Ballast.Core.Scanning;

namespace Ballast.Core.Visualization;

/// <summary>
/// Builds the drawable tile set for a folder's subtree: squarified layout of the direct
/// children, sub-<c>8×8</c> px tiles collapsed into a single per-parent "other" tile,
/// and recursion into folder tiles large enough to show their contents. Tiles are emitted
/// parent-before-children (painter's order) and the recursion only descends into tiles
/// that survive the collapse rule, which bounds the tile count by viewport area.
/// </summary>
public static class TreemapBuilder
{
    /// <summary>Tiles smaller than this (either dimension) collapse into an "other" tile.</summary>
    public const double MinTilePixelSize = 8.0;

    /// <summary>Visible folder border; children are laid out inside the deflated rect.</summary>
    public const double FolderBorderThickness = 2.0;

    /// <summary>Defensive cap so pathological trees can never freeze the renderer.</summary>
    private const int MaxTiles = 150_000;

    public static IReadOnlyList<TreemapTile> Build(SizeNode folder, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var tiles = new List<TreemapTile>();
        if (width >= MinTilePixelSize && height >= MinTilePixelSize)
        {
            AppendChildren(tiles, folder, new TreemapRect(0, 0, width, height));
        }

        return tiles;
    }

    private static void AppendChildren(List<TreemapTile> tiles, SizeNode folder, TreemapRect bounds)
    {
        var entries = CollectEntries(folder);
        if (entries.Count == 0 || tiles.Count >= MaxTiles)
        {
            return;
        }

        var laidOut = LayoutEntries(entries, bounds);

        // Collapse everything below the minimum size into one per-parent "other" tile,
        // then re-layout so the aggregate occupies real layout space without overlaps.
        var small = 0;
        long smallBytes = 0;
        foreach (var entry in laidOut)
        {
            if (entry.Rect.Width < MinTilePixelSize || entry.Rect.Height < MinTilePixelSize)
            {
                small++;
                smallBytes += entry.Bytes;
            }
        }

        if (small > 0)
        {
            var kept = laidOut.Where(e => e.Rect.Width >= MinTilePixelSize && e.Rect.Height >= MinTilePixelSize).ToList();
            var other = new Entry(folder, smallBytes, IsOther: true, Count: small);
            kept.Add(other);
            laidOut = LayoutEntries(kept, bounds);
        }

        foreach (var entry in laidOut)
        {
            if (tiles.Count >= MaxTiles)
            {
                return;
            }

            if (entry.IsOther)
            {
                if (entry.Count > 0)
                {
                    tiles.Add(TreemapTile.ForOther(folder, entry.Rect, entry.Count, entry.Bytes));
                }

                continue;
            }

            var node = entry.Node!;
            tiles.Add(TreemapTile.ForNode(node, entry.Rect));
            if (node.IsDirectory)
            {
                var inner = entry.Rect.Deflate(FolderBorderThickness, FolderBorderThickness);
                if (inner.Width >= MinTilePixelSize && inner.Height >= MinTilePixelSize)
                {
                    AppendChildren(tiles, node, inner);
                }
            }
        }
    }

    /// <summary>Positive-size children sorted by size desc (ordinal name tie-break).</summary>
    private static List<Entry> CollectEntries(SizeNode folder) => folder.Children
        .Where(c => c.TotalSize > 0)
        .OrderByDescending(c => c.TotalSize)
        .ThenBy(c => c.Name, StringComparer.Ordinal)
        .Select(c => new Entry(c, c.TotalSize, IsOther: false, Count: 1))
        .ToList();

    private static List<Entry> LayoutEntries(List<Entry> entries, TreemapRect bounds)
    {
        var weights = new double[entries.Count];
        for (var i = 0; i < entries.Count; i++)
        {
            weights[i] = entries[i].Bytes;
        }

        var rects = SquarifiedLayout.Layout(weights, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        var result = new List<Entry>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            result.Add(entries[i] with { Rect = rects[i] });
        }

        return result;
    }

    private sealed record Entry(SizeNode? Node, long Bytes, bool IsOther, int Count)
    {
        public TreemapRect Rect { get; init; }
    }
}
