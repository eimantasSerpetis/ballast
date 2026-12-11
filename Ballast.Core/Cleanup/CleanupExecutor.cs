using Ballast.Core.Platform;

namespace Ballast.Core.Cleanup;

/// <summary>Status of one entry after the delete chain ran.</summary>
public enum CleanupItemStatus
{
    /// <summary>Moved to the OS trash; restorable while it stays there.</summary>
    DeletedToTrash,

    /// <summary>Permanently deleted after the explicit confirm gate.</summary>
    DeletedPermanently,

    /// <summary>Restored by undo.</summary>
    Restored,

    /// <summary>Blocked by the protected-path re-check (defense in depth).</summary>
    BlockedProtected,

    /// <summary>OS refused, or the explicit permanent-delete confirm was missing.</summary>
    Failed,
}

/// <summary>Per-item outcome of a cleanup run.</summary>
public sealed record CleanupItemResult(
    CleanupEntry Entry,
    CleanupItemStatus Status,
    string? TrashDestination,
    string? Error,
    DateTimeOffset TimestampUtc)
{
    public bool Success => Status is CleanupItemStatus.DeletedToTrash
        or CleanupItemStatus.DeletedPermanently
        or CleanupItemStatus.Restored;
}

/// <summary>Whole-run outcome: per-item results plus the freed-bytes total for the done summary.</summary>
public sealed record CleanupRunResult(IReadOnlyList<CleanupItemResult> Items, DateTimeOffset CompletedUtc)
{
    public long FreedBytes => Items.Where(i => i.Success).Sum(i => i.Entry.Bytes);
}

/// <summary>
/// The safe-cleanup chain (docs/suggestion-engine.md "Deletion pipeline"): for every entry —
/// protected-path re-check (defense in depth, step 3), OS delete (step 4), one action-log
/// line per attempt, success or failure (step 5). The permanent path is gated by an explicit
/// boolean; without it every entry fails with "not confirmed" and is still logged.
/// Destructive OS work is delegated to <see cref="IPlatformServices"/>, so tests run on fakes.
/// </summary>
public sealed class CleanupExecutor
{
    private readonly IPlatformServices _platform;
    private readonly IProtectedPathSource _protectedPaths;
    private readonly ActionLog _log;
    private readonly Func<DateTimeOffset> _now;

    public CleanupExecutor(
        IPlatformServices platform,
        IProtectedPathSource protectedPaths,
        ActionLog log,
        Func<DateTimeOffset>? now = null)
    {
        _platform = platform;
        _protectedPaths = protectedPaths;
        _log = log;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Moves each entry to the OS trash, then logs each attempt.</summary>
    public CleanupRunResult DeleteToTrash(
        IReadOnlyList<CleanupEntry> entries,
        IProgress<CleanupItemResult>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<CleanupItemResult>(entries.Count);
        foreach (var entry in entries)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                results.Add(Fail(entry, CleanupItemStatus.Failed, "Cancelled.", progress));
                continue;
            }

            results.Add(TryOne(
                entry,
                CleanupItemStatus.DeletedToTrash,
                static (platform, path) =>
                {
                    var move = platform.MoveToTrash([path]);
                    var item = move.Count > 0 ? move[0] : null;
                    return item is null
                        ? (false, null, "OS returned no result.")
                        : (item.Moved, item.TrashDestination, item.Error ?? (item.Moved ? null : "Move failed."));
                },
                progress));
        }

        return new CleanupRunResult(results, _now());
    }

    /// <summary>
    /// Permanently deletes each entry. <paramref name="confirmed"/> must be true — the
    /// explicit irreversible-delete confirmation (checkbox + button) that reached this
    /// method. Every attempt is logged as <see cref="ActionLogEntry.PermanentMethod"/>.
    /// </summary>
    public CleanupRunResult DeletePermanently(
        IReadOnlyList<CleanupEntry> entries,
        bool confirmed,
        IProgress<CleanupItemResult>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<CleanupItemResult>(entries.Count);
        foreach (var entry in entries)
        {
            if (!confirmed)
            {
                results.Add(Fail(entry, CleanupItemStatus.Failed, "Permanent deletion was not confirmed.", progress));
                continue;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                results.Add(Fail(entry, CleanupItemStatus.Failed, "Cancelled.", progress));
                continue;
            }

            results.Add(TryOne(
                entry,
                CleanupItemStatus.DeletedPermanently,
                static (platform, path) =>
                {
                    var result = platform.PermanentDelete(path);
                    return (result.Deleted, null, result.Error ?? (result.Deleted ? null : "Deletion failed."));
                },
                progress));
        }

        return new CleanupRunResult(results, _now());
    }

    /// <summary>
    /// Best-effort undo of a completed trash run: restores every restorable item, honestly
    /// reporting per-item failures. Restores run in reverse-delete order so folder structure
    /// is recreated before nested items.
    /// </summary>
    public CleanupRunResult Undo(IReadOnlyList<CleanupItemResult> lastRun, IProgress<CleanupItemResult>? progress = null)
    {
        var restorable = lastRun
            .Where(i => i.Status == CleanupItemStatus.DeletedToTrash && i.TrashDestination is not null)
            .Reverse()
            .ToList();
        var results = new List<CleanupItemResult>(restorable.Count);
        foreach (var item in restorable)
        {
            var entry = item.Entry;
            var restore = _platform.RestoreFromTrash(item.TrashDestination!);
            var status = restore.Success ? CleanupItemStatus.Restored : CleanupItemStatus.Failed;
            _log.Append(new ActionLogEntry(
                TimestampUtc: _now(),
                FullPath: entry.FullPath,
                IsDirectory: entry.IsDirectory,
                Bytes: entry.Bytes,
                ModifiedUtc: entry.ModifiedUtc,
                Method: ActionLogEntry.RestoreMethod,
                TrashDestination: item.TrashDestination,
                Success: restore.Success,
                Error: restore.Error ?? (restore.Success ? null : "Restore failed.")));
            var result = new CleanupItemResult(
                entry, status, item.TrashDestination, restore.Error, _now());
            results.Add(result);
            progress?.Report(result);
        }

        return new CleanupRunResult(results, _now());
    }

    /// <summary>The undoable items of a run, for the done summary (permanent entries excluded).</summary>
    public static IReadOnlyList<CleanupItemResult> RestorableItems(CleanupRunResult run) => [.. run.Items
        .Where(i => i.Status == CleanupItemStatus.DeletedToTrash && i.TrashDestination is not null)];

    private static long FreedBytesOf(List<CleanupItemResult> results) =>
        results.Where(r => r.Success).Sum(r => r.Entry.Bytes);

    private CleanupItemResult TryOne(
        CleanupEntry entry,
        CleanupItemStatus successStatus,
        Func<IPlatformServices, string, (bool Success, string? Destination, string? Error)> delete,
        IProgress<CleanupItemResult>? progress)
    {
        // Defense in depth (pipeline step 3): suggestions already dropped protected paths at
        // generation time, but the queue could have been mutated after review — re-check now.
        if (_protectedPaths.IsProtected(entry.FullPath))
        {
            return Fail(entry, CleanupItemStatus.BlockedProtected, "Protected path.", progress);
        }

        bool success;
        string? destination = null;
        string? error = null;
        try
        {
            (success, destination, error) = delete(_platform, entry.FullPath);
        }
        catch (Exception ex)
        {
            success = false;
            error = ex.Message;
        }

        if (!success && destination is not null)
        {
            destination = null; // a failed move leaves nothing restorable behind
        }

        var timestamp = _now();
        _log.Append(new ActionLogEntry(
            TimestampUtc: timestamp,
            FullPath: entry.FullPath,
            IsDirectory: entry.IsDirectory,
            Bytes: entry.Bytes,
            ModifiedUtc: entry.ModifiedUtc,
            Method: successStatus == CleanupItemStatus.DeletedPermanently
                ? ActionLogEntry.PermanentMethod
                : ActionLogEntry.TrashMethod,
            TrashDestination: destination,
            Success: success,
            Error: error ?? (success ? null : "Delete failed.")));

        var result = new CleanupItemResult(
            entry,
            success ? successStatus : CleanupItemStatus.Failed,
            destination,
            error,
            timestamp);
        progress?.Report(result);
        return result;
    }

    private CleanupItemResult Fail(
        CleanupEntry entry, CleanupItemStatus status, string error, IProgress<CleanupItemResult>? progress)
    {
        var timestamp = _now();
        _log.Append(new ActionLogEntry(
            TimestampUtc: timestamp,
            FullPath: entry.FullPath,
            IsDirectory: entry.IsDirectory,
            Bytes: entry.Bytes,
            ModifiedUtc: entry.ModifiedUtc,
            Method: status == CleanupItemStatus.BlockedProtected ? ActionLogEntry.TrashMethod : ActionLogEntry.PermanentMethod,
            TrashDestination: null,
            Success: false,
            Error: error));
        var result = new CleanupItemResult(entry, status, null, error, timestamp);
        progress?.Report(result);
        return result;
    }
}
