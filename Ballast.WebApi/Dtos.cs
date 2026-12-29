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
        DateTimeOffset ModifiedUtc,
        bool IsProtected);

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
        bool HasTree,
        long Errors);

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

    // --- Slice 22: results tabs (stats / largest / filter / suggestions) ---

    /// <summary>Bytes + file count of one extension category (Core ExtensionCategory display name).</summary>
    public sealed record CategoryStatDto(string Category, long FileCount, long Bytes);

    /// <summary>Bytes + file count of one individual extension (no leading dot, lowercase).</summary>
    public sealed record ExtensionStatDto(string Extension, string Category, long FileCount, long Bytes);

    /// <summary>Scan totals (identical to the scan summary) + extension-category distribution.</summary>
    public sealed record StatsDto(
        long Files,
        long Folders,
        long TotalBytes,
        long ReparsePoints,
        long Errors,
        IReadOnlyList<CategoryStatDto> Categories,
        IReadOnlyList<ExtensionStatDto> TopExtensions);

    /// <summary>One row of a largest-files/folders list or a filter result. <see cref="Category"/> is empty for folders.</summary>
    public sealed record ResultRowDto(
        string Name,
        string Path,
        bool IsDirectory,
        long Size,
        DateTimeOffset ModifiedUtc,
        string Category,
        bool IsReparsePoint,
        bool IsProtected);

    /// <summary>Top-N list over the retained tree (Core LargestQuery ordering); matched totals cover the whole tree.</summary>
    public sealed record LargestDto(string Kind, int Top, long MatchedCount, long MatchedBytes, IReadOnlyList<ResultRowDto> Rows);

    /// <summary>Bounded filter result: totals over ALL matches, at most <c>ResultsService.MaxFilterRows</c> rows.</summary>
    public sealed record FilterResultDto(long MatchedCount, long MatchedBytes, bool Truncated, IReadOnlyList<ResultRowDto> Rows);

    /// <summary>Per-file evidence backing a suggestion item (Core SuggestionEvidence).</summary>
    public sealed record SuggestionEvidenceDto(string Path, long Bytes, DateTimeOffset ModifiedUtc);

    /// <summary>One suggestion item: a matched file or a matched folder subtree.</summary>
    public sealed record SuggestionItemDto(
        string Path,
        bool IsDirectory,
        long Bytes,
        int EvidenceCount,
        IReadOnlyList<SuggestionEvidenceDto> Evidence,
        bool IsProtected);

    /// <summary>All items matched by one rule, with the rule's risk level and rendered explanation.</summary>
    public sealed record SuggestionGroupDto(
        string RuleId,
        string Category,
        string Description,
        string Risk,
        string Explanation,
        long TotalBytes,
        IReadOnlyList<SuggestionItemDto> Items);

    /// <summary>Rule-engine output for one scan; protected/ancestor items were already dropped by the engine.</summary>
    public sealed record SuggestionsDto(long TotalBytes, IReadOnlyList<SuggestionGroupDto> Groups);

    // --- Slice 31: suggestion summaries / grouped rows / folder-group queueing ---

    /// <summary>Group summary served by GET /suggestions (no item arrays — summaries only, slice 31).</summary>
    public sealed record SuggestionSummaryGroupDto(
        string RuleId,
        string Category,
        string Description,
        string Risk,
        string Explanation,
        int ItemCount,
        long TotalBytes,
        string Layout);

    public sealed record SuggestionSummariesDto(long TotalBytes, IReadOnlyList<SuggestionSummaryGroupDto> Groups);

    /// <summary>One grouped suggestion row: folder row or matched file row (decision 72).</summary>
    public sealed record SuggestionRowDto(
        string Path,
        string Name,
        bool IsDirectory,
        long Bytes,
        int FileCount,
        DateTimeOffset? ModifiedUtc,
        bool IsProtected);

    /// <summary>One page of grouped rows plus the "… more" totals and header counters (slice 31).</summary>
    public sealed record SuggestionRowsDto(
        string RuleId,
        string View,
        string Path,
        int Offset,
        int Limit,
        int RemainingCount,
        long RemainingBytes,
        int MatchedCount,
        long MatchedBytes,
        int ShownCount,
        long ShownBytes,
        IReadOnlyList<SuggestionRowDto> Rows);

    /// <summary>Request body of POST /api/queue/add-suggestion (decision 74).</summary>
    public sealed record QueueAddSuggestionRequest(
        string ScanId,
        string RuleId,
        string? FolderPath,
        long? MinBytes,
        string? Scope);

    // --- Slice 23: cleanup queue ---

    /// <summary>One item offered to the queue: risk level + source scan travel with the entry (never recomputed later).</summary>
    public sealed record QueueItemDto(
        string Path,
        bool IsDirectory,
        long Bytes,
        string Risk,
        string SourceScanId);

    /// <summary>One queued entry as served; <see cref="Missing"/> is advisory (existence re-checked at list time, entry stays).</summary>
    public sealed record QueueEntryDto(
        string Path,
        bool IsDirectory,
        long Bytes,
        string Risk,
        string SourceScanId,
        DateTimeOffset AddedUtc,
        bool Missing);

    /// <summary>Whole queue payload: count + entries (badge and page both read this).</summary>
    public sealed record QueueDto(int Count, IReadOnlyList<QueueEntryDto> Entries);

    /// <summary>Per-item add result: outcome "added" | "duplicate" | "protected" | "invalid" (+ reason when not added).</summary>
    public sealed record QueueAddOutcomeDto(string Path, string Outcome, string? Reason);

    /// <summary>Add response: how many actually entered the queue plus every per-item outcome.</summary>
    public sealed record QueueAddResultDto(int AddedCount, IReadOnlyList<QueueAddOutcomeDto> Outcomes);

    /// <summary>Remove request: the paths to drop from the queue (case-insensitive).</summary>
    public sealed record QueueRemoveRequest(IReadOnlyList<string> Paths);

    // --- Slice 24: safe delete (guarded destructive chain) ---

    /// <summary>Per-risk breakdown of the whole queue for the review/confirm screens (server-computed totals only).</summary>
    public sealed record QueueDryRunTotalsDto(
        int TotalCount,
        long TotalBytes,
        int SafeCount,
        long SafeBytes,
        int ReviewCount,
        long ReviewBytes,
        int RiskyCount,
        long RiskyBytes);

    /// <summary>One dry-run row; <see cref="Reason"/> explains a permanent-gate flag.</summary>
    public sealed record QueueDryRunItemDto(string Path, bool IsDirectory, long Bytes, string Risk, string? Reason);

    /// <summary>Dry-run result: totals, the trash batch, the permanent-gate items, and the missing report.</summary>
    public sealed record QueueDryRunDto(
        QueueDryRunTotalsDto Totals,
        IReadOnlyList<QueueDryRunItemDto> TrashItems,
        IReadOnlyList<QueueDryRunItemDto> PermanentItems,
        IReadOnlyList<QueueDryRunItemDto> MissingItems);

    /// <summary>Delete request. The guard requires the X-Ballast-Confirm header AND confirmed=true; permanent=true is the gated irreversible path.</summary>
    public sealed record QueueDeleteRequest(IReadOnlyList<string>? Paths, bool Confirmed, bool Permanent);

    public sealed record QueueUndoRequest(bool Confirmed);

    /// <summary>Per-item outcome: status "recycled" | "permanent" | "restored" | "failed" | "missing".</summary>
    public sealed record QueueResultRow(
        string Path,
        bool IsDirectory,
        long Bytes,
        string Status,
        string? Error,
        string? TrashDestination);

    public sealed record QueueDeleteResultDto(long FreedBytes, bool CanUndo, IReadOnlyList<QueueResultRow> Results);

    /// <summary>One action-log line (audit trail tail).</summary>
    public sealed record QueueLogEntryDto(
        DateTimeOffset TimestampUtc,
        string FullPath,
        bool IsDirectory,
        long Bytes,
        string Method,
        string? TrashDestination,
        bool Success,
        string? Error);

    /// <summary>Slice 32: show a path in the OS file manager (non-destructive, JSON-only binding).</summary>
    public sealed record RevealRequest(string? Path);
}
