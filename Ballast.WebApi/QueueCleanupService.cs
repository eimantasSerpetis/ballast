using Ballast.Core.Cleanup;
using Ballast.Core.Platform;
using Ballast.Core.Rules;

namespace Ballast.WebApi;

/// <summary>
/// Slice 24 safe-delete orchestration. Every destructive operation runs through Core's
/// <see cref="CleanupExecutor"/> — no deletion logic lives in the API layer. Dry-run is
/// quota-aware (Core <see cref="TrashQuotaEvaluator"/>) and flags oversized items for the
/// permanent gate; delete batches re-verify existence (missing = reported result, not
/// fatal), then trash or gated-permanent delete, then per-item results, an action-log
/// line per attempt (inside the executor), and successful entries leave the queue.
/// The last batch is held in memory for the best-effort undo.
/// </summary>
public sealed class QueueCleanupService
{
    private readonly QueueService _queue;
    private readonly IPlatformServices _platform;
    private readonly ActionLog _log;
    private readonly CleanupExecutor _executor;
    private readonly object _lock = new();
    private CleanupRunResult? _lastRun;

    public QueueCleanupService(
        QueueService queue,
        IPlatformServices platform,
        IProtectedPathSource protectedPaths,
        string actionLogPath,
        Func<DateTimeOffset>? now = null)
    {
        _queue = queue;
        _platform = platform;
        _log = new ActionLog(actionLogPath);
        _executor = new CleanupExecutor(platform, protectedPaths, _log, now);
    }

    /// <summary>
    /// The review step (Brief §6: review screen before any delete): totals + per-risk
    /// breakdown of the whole queue, quota-aware trash/permanent split, and the missing
    /// report. Read-only — nothing here touches the trash or the log.
    /// </summary>
    public Dtos.QueueDryRunDto DryRun()
    {
        var all = _queue.ListWithFlags();
        var entries = all.Select(i => ToCleanupEntry(i.Entry)).ToList();
        var verdictByPath = TrashQuotaEvaluator
            .Evaluate(entries, root => _platform.GetTrashQuota(root))
            .GroupBy(v => v.Entry.FullPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var trash = new List<Dtos.QueueDryRunItemDto>();
        var permanent = new List<Dtos.QueueDryRunItemDto>();
        var missing = new List<Dtos.QueueDryRunItemDto>();
        foreach (var (entry, isMissing) in all)
        {
            if (isMissing)
            {
                missing.Add(ToDryRunItem(entry, null));
                continue;
            }

            var verdict = verdictByPath[entry.Path];
            (verdict.Permanent ? permanent : trash).Add(ToDryRunItem(entry, verdict.Reason));
        }

        var totals = CleanupTotals.Compute(entries);
        return new Dtos.QueueDryRunDto(
            new Dtos.QueueDryRunTotalsDto(
                totals.TotalCount, totals.TotalBytes,
                totals.SafeCount, totals.SafeBytes,
                totals.ReviewCount, totals.ReviewBytes,
                totals.RiskyCount, totals.RiskyBytes),
            trash, permanent, missing);
    }

    /// <summary>
    /// Deletes the given paths (null/empty = the whole queue). <paramref name="confirmed"/>
    /// must be true — the endpoint guard already enforced header + payload; it is forwarded
    /// to the executor as defense in depth. Trash mode never sends oversized items to the
    /// OS (the shell would permanently destroy them): they are reported as failed and stay
    /// queued until confirmed for permanent deletion. Successful entries are removed from
    /// the queue; missing/gated/failed ones stay.
    /// </summary>
    public Dtos.QueueDeleteResultDto Delete(IReadOnlyList<string>? paths, bool permanent, bool confirmed)
    {
        lock (_lock)
        {
            var all = _queue.ListWithFlags();
            IEnumerable<(QueueEntry Entry, bool Missing)> selected = all;
            if (paths is { Count: > 0 })
            {
                var wanted = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
                selected = all.Where(i => wanted.Contains(i.Entry.Path));
            }

            var results = new List<Dtos.QueueResultRow>();
            var present = new List<CleanupEntry>();
            foreach (var (entry, isMissing) in selected)
            {
                if (isMissing)
                {
                    // Existence re-verify: missing = reported result, not fatal (slice 24).
                    results.Add(new Dtos.QueueResultRow(
                        entry.Path, entry.IsDirectory, entry.Bytes, "missing",
                        "Path no longer exists on disk.", null));
                }
                else
                {
                    present.Add(ToCleanupEntry(entry));
                }
            }

            CleanupRunResult run;
            if (permanent)
            {
                run = _executor.DeletePermanently(present, confirmed);
            }
            else
            {
                var trashBatch = new List<CleanupEntry>();
                foreach (var verdict in TrashQuotaEvaluator.Evaluate(present, root => _platform.GetTrashQuota(root)))
                {
                    if (verdict.Permanent)
                    {
                        results.Add(new Dtos.QueueResultRow(
                            verdict.Entry.FullPath, verdict.Entry.IsDirectory, verdict.Entry.Bytes, "failed",
                            "Oversized for the recycle-bin quota — permanent deletion requires its own confirmation.",
                            null));
                    }
                    else
                    {
                        trashBatch.Add(verdict.Entry);
                    }
                }

                run = _executor.DeleteToTrash(trashBatch);
            }

            foreach (var item in run.Items)
            {
                results.Add(ToRow(item));
            }

            var successful = run.Items.Where(i => i.Success).Select(i => i.Entry.FullPath).ToList();
            if (successful.Count > 0)
            {
                _queue.Remove(successful);
            }

            _lastRun = run;
            return new Dtos.QueueDeleteResultDto(
                run.FreedBytes,
                CanUndo: CleanupExecutor.RestorableItems(run).Count > 0,
                results);
        }
    }

    /// <summary>
    /// Best-effort undo of the last batch (Core executor: reverse-order trash restore,
    /// per-item failures reported, every attempt logged as "restore"). One shot — the
    /// batch is consumed; undoing again returns an empty result.
    /// </summary>
    public Dtos.QueueDeleteResultDto Undo()
    {
        lock (_lock)
        {
            var last = _lastRun;
            _lastRun = null;
            if (last is null)
            {
                return new Dtos.QueueDeleteResultDto(0, CanUndo: false, []);
            }

            var run = _executor.Undo(last.Items);
            return new Dtos.QueueDeleteResultDto(0, CanUndo: false, [.. run.Items.Select(ToRow)]);
        }
    }

    /// <summary>Tail of the action log (audit trail, Brief §6), newest last.</summary>
    public IReadOnlyList<Dtos.QueueLogEntryDto> LogTail(int max = 200)
    {
        var entries = _log.Read();
        return [.. entries.Skip(Math.Max(0, entries.Count - Math.Max(1, max)))
            .Select(e => new Dtos.QueueLogEntryDto(
                e.TimestampUtc, e.FullPath, e.IsDirectory, e.Bytes,
                e.Method, e.TrashDestination, e.Success, e.Error))];
    }

    private static Dtos.QueueDryRunItemDto ToDryRunItem(QueueEntry entry, string? reason) =>
        new(entry.Path, entry.IsDirectory, entry.Bytes, entry.Risk, reason);

    private static CleanupEntry ToCleanupEntry(QueueEntry entry) => new(
        entry.Path,
        entry.IsDirectory,
        entry.Bytes,
        RuleId: "queued",
        RuleDescription: "Queued manually",
        Risk: entry.Risk switch
        {
            "safe" => SuggestionRisk.Safe,
            "risky" => SuggestionRisk.Risky,
            _ => SuggestionRisk.Review,
        });

    private static Dtos.QueueResultRow ToRow(CleanupItemResult item) => new(
        item.Entry.FullPath,
        item.Entry.IsDirectory,
        item.Entry.Bytes,
        item.Status switch
        {
            CleanupItemStatus.DeletedToTrash => "recycled",
            CleanupItemStatus.DeletedPermanently => "permanent",
            CleanupItemStatus.Restored => "restored",
            _ => "failed",
        },
        item.Error,
        item.TrashDestination);
}
