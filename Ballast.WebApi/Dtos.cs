namespace Ballast.WebApi;

/// <summary>
/// Hand-written DTOs for the prototype API (decision 51: thin, no codegen).
/// Serialized with ASP.NET's default web JSON options (camelCase) at the endpoint layer.
/// </summary>
public static class Dtos
{
    public sealed record QuickTargetDto(string Label, string Path);

    /// <summary>One drive card on the Home screen; <see cref="UsageLevel"/> is "ok" / "warn" / "full"
    /// (&lt;70% / 70–90% / ≥90%, mirroring the App's DriveRowViewModel thresholds).</summary>
    public sealed record DriveDto(
        string RootPath,
        string VolumeLabel,
        long UsedBytes,
        long TotalBytes,
        double UsedFraction,
        string UsageLevel);

    public sealed record TargetsDto(
        IReadOnlyList<DriveDto> Drives,
        IReadOnlyList<QuickTargetDto> QuickTargets,
        IReadOnlyList<string> RecentTargets,
        IReadOnlyList<HistoryEntryDto> History);

    /// <summary>One persisted scan-history row (decision 58): metadata only, newest first.</summary>
    public sealed record HistoryEntryDto(
        string Path,
        DateTimeOffset StartedUtc,
        long DurationMs,
        string Status,
        long Files,
        long Folders,
        long Bytes);

    public sealed record StartScanRequest(string Path);

    public sealed record StartScanResponseDto(string ScanId);

    /// <summary>Live progress snapshot (decision 18: honest counters; ETA only when the estimator deems it meaningful).</summary>
    public sealed record ProgressDto(
        string Status,
        string? RootPath,
        long Files,
        long Bytes,
        long DirectoriesDiscovered,
        long DirectoriesPending,
        long Errors,
        string? CurrentDirectory,
        double ElapsedSeconds,
        double? FilesPerSecond,
        double? BytesPerSecond,
        double? EtaSeconds);

    /// <summary>Terminal scan event.</summary>
    public sealed record ScanSummaryDto(
        string Status,
        string RootPath,
        long Files,
        long Directories,
        long ReparsePoints,
        long Errors,
        long TotalBytes,
        double ElapsedSeconds,
        string? ErrorMessage);

    /// <summary>One child row of a folder in the lazy tree.</summary>
    public sealed record NodeDto(
        string Name,
        string Path,
        bool IsDirectory,
        bool IsReparsePoint,
        long FileSize,
        long TotalSize,
        bool IsComplete,
        bool HasErrors,
        DateTimeOffset ModifiedUtc);

    /// <summary>One folder level; children are size-sorted descending (ordinal name tie-break).</summary>
    public sealed record ChildrenDto(string Path, long TotalSize, bool IsComplete, IReadOnlyList<NodeDto> Children);

    /// <summary>One finished scan session as known to the host (retained or evicted tree).
    /// Lets the UI offer "reopen retained results" for history rows still in memory.</summary>
    public sealed record SessionDto(
        string ScanId,
        string Path,
        string Status,
        long Files,
        long Folders,
        long Bytes,
        double ElapsedSeconds,
        bool HasTree);

    /// <summary>One row of an arbitrary-path explorer listing (decision 58). Access-denied
    /// directories appear as stub rows: visible, but with no details (size/modified zeroed).</summary>
    public sealed record ExplorerRowDto(
        string Name,
        string Path,
        bool IsDir,
        long Size,
        DateTimeOffset ModifiedUtc,
        bool IsReparsePoint,
        bool AccessDenied);

    /// <summary>Non-recursive quick stats of one folder: direct children only, one enumeration.</summary>
    public sealed record ExplorerStatsDto(long FileCount, long FolderCount, long TotalSize);

    /// <summary>Explorer listing of one folder. <see cref="AccessDenied"/> at folder level means
    /// the folder itself could not be read (rows empty, stats zero) — never an HTTP 500.</summary>
    public sealed record ExplorerListDto(
        string Path,
        string Name,
        bool AccessDenied,
        ExplorerStatsDto Stats,
        IReadOnlyList<ExplorerRowDto> Rows);
}
