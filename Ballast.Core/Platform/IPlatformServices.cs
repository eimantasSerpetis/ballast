namespace Ballast.Core.Platform;

/// <summary>
/// One scannable volume: a local fixed or removable drive with ready medium.
/// Network drives are out of MVP (decision 5).
/// </summary>
/// <param name="RootPath">Root path with trailing separator, e.g. "C:\".</param>
/// <param name="VolumeLabel">Volume label, empty when none is set.</param>
/// <param name="TotalBytes">Formatted capacity of the volume.</param>
/// <param name="FreeBytes">Free bytes on the volume.</param>
public sealed record DriveModel(
    string RootPath,
    string VolumeLabel,
    long TotalBytes,
    long FreeBytes)
{
    /// <summary>Bytes in use by data (clamped at zero; quota/reserved quirks can make free > total).</summary>
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
}

/// <summary>Trash capacity of one volume, as observed by the OS (slice 08).</summary>
/// <param name="VolumeRoot">Volume root with trailing separator, e.g. "C:\".</param>
/// <param name="CapacityBytes">Maximum bytes the trash may hold on this volume.</param>
/// <param name="UsedBytes">Bytes currently held by the trash on this volume.</param>
public sealed record TrashQuota(string VolumeRoot, long CapacityBytes, long UsedBytes);

/// <summary>Per-item result of <see cref="IPlatformServices.MoveToTrash"/>.</summary>
public sealed record TrashMoveResultItem(string SourcePath, bool Moved, string? TrashDestination, string? Error)
{
    public static TrashMoveResultItem Ok(string sourcePath, string? destination) =>
        new(sourcePath, true, destination, null);

    public static TrashMoveResultItem Fail(string sourcePath, string error) =>
        new(sourcePath, false, null, error);
}

/// <summary>Result of restoring one trashed item by its trash destination path.</summary>
public sealed record RestoreResult(string TrashDestination, string? RestoredPath, string? Error)
{
    public bool Success => Error is null;
}

/// <summary>Result of a permanent (non-restorable) deletion of one path.</summary>
public sealed record PermanentDeleteResult(string Path, bool Deleted, string? Error);

/// <summary>
/// OS-facing services that are not filesystem enumeration (that is <see cref="Ballast.Core.FileSystem.IFileSystem"/>).
/// Implemented in Ballast.Platform; fakes live in test projects. Trash operations (slice 08) are
/// the OS delete layer: every implementation must report per-item results and never throw.
/// </summary>
public interface IPlatformServices
{
    /// <summary>Lists the drives the user can pick as a scan target. Never throws.</summary>
    IReadOnlyList<DriveModel> GetDrives();

    /// <summary>
    /// Known quick-target folders for the Home screen (decision 47): Downloads, Documents,
    /// Desktop and the user profile root. Only folders that exist are returned; never throws.
    /// </summary>
    IReadOnlyList<QuickTarget> GetQuickTargets();

    /// <summary>True when the OS provides a trash layer the delete chain can rely on.</summary>
    bool SupportsTrash { get; }

    /// <summary>Trash capacity for <paramref name="volumeRoot"/> (e.g. "C:\"), or null when unknown.</summary>
    TrashQuota? GetTrashQuota(string volumeRoot);

    /// <summary>
    /// Moves each path to the OS trash. Oversized items are never silently destroyed:
    /// the OS either recycles them or reports failure, which is surfaced per item.
    /// </summary>
    IReadOnlyList<TrashMoveResultItem> MoveToTrash(IReadOnlyList<string> paths);

    /// <summary>Restores one item from the trash by the destination recorded at move time. Best effort, never throws.</summary>
    RestoreResult RestoreFromTrash(string trashDestination);

/// <summary>Permanently deletes one path (explicit-confirm gate is the caller's responsibility).</summary>
PermanentDeleteResult PermanentDelete(string path);

    /// <summary>
    /// Shows <paramref name="path"/> in the OS file manager: a folder is opened, a file is
    /// selected in its parent folder. Absolute, existing paths only; returns false instead of
    /// throwing when the path is refused or the OS launch fails (slice 32, decision 76).
    /// </summary>
    bool RevealInShell(string path);
}

/// <summary>One Home-screen quick target chip: friendly label plus the folder to scan.</summary>
public sealed record QuickTarget(string Label, string Path);
