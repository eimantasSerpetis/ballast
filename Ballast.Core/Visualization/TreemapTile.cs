using Ballast.Core.Scanning;

namespace Ballast.Core.Visualization;

/// <summary>
/// One drawable treemap rectangle. Either a real tree node (file, folder) or an
/// aggregate "other" tile standing in for children too small to draw individually.
/// </summary>
public sealed class TreemapTile
{
    private TreemapTile()
    {
    }

    public required SizeNode Node { get; init; }

    public required TreemapRect Rect { get; init; }

    public required bool IsFolder { get; init; }

    /// <summary>True when this tile aggregates children below the minimum tile size.</summary>
    public bool IsOtherTile { get; private init; }

    /// <summary>Collapsed child count (1 for real tiles).</summary>
    public int ChildCount { get; private init; } = 1;

    /// <summary>Bytes represented by the tile (aggregated for "other" tiles).</summary>
    public long Bytes { get; private init; }

    /// <summary>Category for file tiles; folders and "other" tiles report Other.</summary>
    public ExtensionCategory Category { get; private init; } = ExtensionCategory.Other;

    public static TreemapTile ForNode(SizeNode node, TreemapRect rect) => new()
    {
        Node = node,
        Rect = rect,
        IsFolder = node.IsDirectory,
        Bytes = node.TotalSize,
        Category = node.IsDirectory ? ExtensionCategory.Other : ExtensionCategoryClassifier.Classify(node.Name),
    };

    public static TreemapTile ForOther(SizeNode parent, TreemapRect rect, int count, long bytes) => new()
    {
        Node = parent,
        Rect = rect,
        IsFolder = false,
        IsOtherTile = true,
        ChildCount = count,
        Bytes = bytes,
        Category = ExtensionCategory.Other,
    };
}
