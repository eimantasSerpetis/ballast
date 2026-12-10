namespace Ballast.Core.Scanning;

/// <summary>
/// Node of the size tree produced by <see cref="Scanner"/>.
/// Sizes are meaningful once <see cref="IsComplete"/> is true; cancelled scans leave
/// not-yet-completed nodes with partial totals, flagged via <see cref="IsComplete"/>.
/// </summary>
public sealed class SizeNode
{
    internal List<SizeNode> ChildrenList = [];

    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public bool IsDirectory { get; init; }

    /// <summary>Junction/symlink directory: recorded, never followed, total size 0.</summary>
    public bool IsReparsePoint { get; init; }

    /// <summary>Entry's last-write time (UTC) as reported by enumeration; MinValue when unknown.</summary>
    public DateTimeOffset ModifiedUtc { get; internal set; }

    /// <summary>Bytes of the files that are direct children of this node.</summary>
    public long FileSize { get; internal set; }

    /// <summary>Direct files + completed subdirectories. Only final when <see cref="IsComplete"/>.</summary>
    public long TotalSize { get; internal set; }

    public bool IsComplete { get; internal set; }

    /// <summary>True when this directory's own enumeration failed (access denied, vanished, ...).</summary>
    public bool HasErrors { get; internal set; }

    public SizeNode? Parent { get; internal set; }

    public IReadOnlyList<SizeNode> Children => ChildrenList;

    internal long CompletedChildSize;

    /// <summary>Outstanding child-directory computations; 1 means "own enumeration still outstanding".</summary>
    internal int PendingChildren = 1;
}
