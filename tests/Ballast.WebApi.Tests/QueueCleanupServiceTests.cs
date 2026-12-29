using Ballast.Core.Cleanup;
using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Ballast.WebApi;
using Ballast.WebApi.Tests;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 24 safe-delete chain over the queue: dry-run review (totals, per-risk breakdown,
/// quota-aware permanent gate, missing report), guarded delete batches (trash / gated
/// permanent), per-item results, queue updates, undo with per-item failures, and the
/// action-log contract (every attempt logged). Ported from the App's QueueTabViewModelTests
/// — this is the coverage that lets slice 25 remove the Avalonia app.
/// </summary>
public sealed class QueueCleanupServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ballast-cleanup-{Guid.NewGuid():N}");
    private readonly FakeFs _fs = new();
    private readonly FakePlatformServices _platform = new();
    private readonly string _logPath;

    public QueueCleanupServiceTests()
    {
        Directory.CreateDirectory(_directory);
        _logPath = Path.Combine(_directory, "actions.jsonl");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    private QueueCleanupService NewService() => new(
        NewQueue(), _platform, _platform, _logPath);

    private QueueService NewQueue() =>
        new(Path.Combine(_directory, "queue.json"), _fs, _platform.Protected);

    private static Dtos.QueueItemDto Item((string Path, long Bytes, string Risk) i) =>
        new(i.Path, false, i.Bytes, i.Risk, "scan-1");

    private void Queue(params (string Path, long Bytes, string Risk)[] items)
    {
        var outcomes = NewQueue().Add([.. items.Select(Item)]);
        Assert.All(outcomes, o => Assert.Equal("added", o.Outcome));
        foreach (var (path, bytes, _) in items)
        {
            _fs.AddFile(path, bytes);
        }
    }

    // --- dry-run review ---

    [Fact]
    public void DryRun_Shows_Risk_Breakdown_And_Totals()
    {
        Queue(("C:\\t\\a.tmp", 100, "safe"), ("C:\\t\\b.log", 200, "review"), ("C:\\t\\c.dat", 50, "risky"));
        var service = NewService();

        var review = service.DryRun();

        Assert.Equal(3, review.Totals.TotalCount);
        Assert.Equal(350, review.Totals.TotalBytes);
        Assert.Equal((1, 100L), (review.Totals.SafeCount, review.Totals.SafeBytes));
        Assert.Equal((1, 200L), (review.Totals.ReviewCount, review.Totals.ReviewBytes));
        Assert.Equal((1, 50L), (review.Totals.RiskyCount, review.Totals.RiskyBytes));
        Assert.Empty(review.PermanentItems);
        Assert.Empty(review.MissingItems);
        Assert.Equal(3, review.TrashItems.Count);
    }

    [Fact]
    public void DryRun_FlagsOversized_ForThePermanentGate_TrashBatchExcludesThem()
    {
        _platform.QuotaForVolume = root => new TrashQuota(root, CapacityBytes: 1_000, UsedBytes: 0);
        Queue(("C:\\t\\small.tmp", 10, "safe"), ("C:\\t\\big.iso", 5_000, "safe"));
        var service = NewService();

        var review = service.DryRun();

        Assert.Contains(review.PermanentItems, i => i.Path == "C:\\t\\big.iso");
        Assert.DoesNotContain(review.TrashItems, i => i.Path == "C:\\t\\big.iso");
        Assert.Contains(review.TrashItems, i => i.Path == "C:\\t\\small.tmp");
        Assert.StartsWith("Item is larger than the remaining recycle-bin capacity", review.PermanentItems[0].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void DryRun_Reports_Missing_Entries()
    {
        Queue(("C:\\t\\gone.tmp", 10, "safe"), ("C:\\t\\here.tmp", 20, "safe"));
        _fs.RemoveFile("C:\\t\\gone.tmp");
        var service = NewService();

        var review = service.DryRun();

        Assert.Contains(review.MissingItems, i => i.Path == "C:\\t\\gone.tmp");
        Assert.DoesNotContain(review.TrashItems, i => i.Path == "C:\\t\\gone.tmp");
        Assert.Contains(review.TrashItems, i => i.Path == "C:\\t\\here.tmp");
    }

    // --- delete: trash batch ---

    [Fact]
    public void DeleteAll_Trash_MovesEntries_RemovesSuccessful_KeepsGated()
    {
        _platform.QuotaForVolume = root => new TrashQuota(root, CapacityBytes: 1_000, UsedBytes: 0);
        Queue(("C:\\t\\small.tmp", 10, "safe"), ("C:\\t\\big.iso", 5_000, "safe"));
        var service = NewService();

        var result = service.Delete(null, permanent: false, confirmed: true);

        Assert.Equal(["C:\\t\\small.tmp"], _platform.TrashedPaths);
        Assert.Empty(_platform.PermanentDeletes);
        var gated = Assert.Single(result.Results, r => r.Path == "C:\\t\\big.iso");
        Assert.Equal("failed", gated.Status);
        Assert.Contains("permanent", gated.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("recycled", Assert.Single(result.Results, r => r.Path == "C:\\t\\small.tmp").Status);
        Assert.True(result.CanUndo);

        // Successful entries left the queue; the gated one stays.
        var (_, entries) = NewQueue().List();
        Assert.Equal(["C:\\t\\big.iso"], entries.Select(e => e.Path));
    }

    [Fact]
    public void Delete_PerItem_OnlyTouchesTheSelectedPath()
    {
        Queue(("C:\\t\\a.tmp", 10, "safe"), ("C:\\t\\b.tmp", 20, "safe"));
        var service = NewService();

        var result = service.Delete(["C:\\t\\b.tmp"], permanent: false, confirmed: true);

        Assert.Equal(["C:\\t\\b.tmp"], _platform.TrashedPaths);
        Assert.Single(result.Results);
        var (_, entries) = NewQueue().List();
        Assert.Equal(["C:\\t\\a.tmp"], entries.Select(e => e.Path));
    }

    [Fact]
    public void Delete_MissingAtDeleteTime_IsReported_AndTheBatchContinues()
    {
        Queue(("C:\\t\\gone.tmp", 10, "safe"), ("C:\\t\\fine.tmp", 20, "safe"));
        _fs.RemoveFile("C:\\t\\gone.tmp");
        var service = NewService();

        var result = service.Delete(null, permanent: false, confirmed: true);

        var missing = Assert.Single(result.Results, r => r.Path == "C:\\t\\gone.tmp");
        Assert.Equal("missing", missing.Status);
        Assert.Equal("recycled", Assert.Single(result.Results, r => r.Path == "C:\\t\\fine.tmp").Status);
        Assert.Equal(["C:\\t\\fine.tmp"], _platform.TrashedPaths);
        var (_, entries) = NewQueue().List();
        Assert.Equal(["C:\\t\\gone.tmp"], entries.Select(e => e.Path)); // stays queued
    }

    // --- delete: gated permanent path ---

    [Fact]
    public void Delete_Permanent_RunsOnlyWhenConfirmed_AndLogsAsPermanent()
    {
        Queue(("C:\\t\\big.iso", 5_000, "safe"));
        var service = NewService();

        var refused = service.Delete(null, permanent: true, confirmed: false);
        Assert.Empty(_platform.PermanentDeletes);
        Assert.All(refused.Results, r => Assert.Equal("failed", r.Status));

        var result = service.Delete(null, permanent: true, confirmed: true);
        Assert.Equal(["C:\\t\\big.iso"], _platform.PermanentDeletes);
        Assert.Empty(_platform.TrashedPaths);
        Assert.Equal("permanent", Assert.Single(result.Results).Status);
        Assert.False(result.CanUndo);

        var log = new ActionLog(_logPath).Read();
        Assert.Equal(2, log.Count); // the unconfirmed attempt is logged too (decision 38)
        Assert.Contains(log, e => !e.Success && e.Error == "Permanent deletion was not confirmed.");
        var entry = Assert.Single(log, e => e.Success);
        Assert.Equal(ActionLogEntry.PermanentMethod, entry.Method);
        Assert.False(entry.IsRestorable);

        var (_, entries) = NewQueue().List();
        Assert.Empty(entries);
    }

    [Fact]
    public void Delete_ProtectedReCheck_BlocksAnEntry_InjectedAfterQueueing()
    {
        _platform.Protected = [];
        Queue(("C:\\tmp\\pocket", 5, "safe"), ("C:\\t\\ok.tmp", 1, "safe"));
        var service = NewService();

        // The path becomes protected after the queue was built (defense in depth).
        _platform.Protected = ["C:\\tmp\\pocket"];
        var result = service.Delete(null, permanent: false, confirmed: true);

        var blocked = Assert.Single(result.Results, r => r.Path == "C:\\tmp\\pocket");
        Assert.Equal("failed", blocked.Status);
        Assert.Contains("Protected path", blocked.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("C:\\tmp\\pocket", _platform.TrashedPaths);
        Assert.Equal(["C:\\t\\ok.tmp"], _platform.TrashedPaths);

        var log = new ActionLog(_logPath).Read();
        var blockedEntry = Assert.Single(log, e => e.FullPath == "C:\\tmp\\pocket");
        Assert.False(blockedEntry.Success);
        Assert.Null(blockedEntry.TrashDestination);
    }

    // --- undo ---

    [Fact]
    public void Undo_ReportsPerItemFailures_AndLogsRestores()
    {
        _platform.RestoreHandler = destination => destination.Contains("fail")
            ? new RestoreResult(destination, null, "original path is occupied")
            : new RestoreResult(destination, destination.Replace("\\\\FAKE-BIN\\", "C:\\"), null);
        Queue(("C:\\t\\fail.txt", 10, "safe"), ("C:\\t\\fine.txt", 20, "safe"));
        var service = NewService();

        service.Delete(null, permanent: false, confirmed: true);
        var undo = service.Undo();

        Assert.Equal(2, undo.Results.Count);
        var failed = Assert.Single(undo.Results, r => r.Status == "failed");
        Assert.Equal("C:\\t\\fail.txt", failed.Path);
        Assert.Contains("occupied", failed.Error, StringComparison.Ordinal);
        Assert.Contains(undo.Results, r => r.Status == "restored" && r.Path == "C:\\t\\fine.txt");

        var log = new ActionLog(_logPath).Read();
        Assert.Equal(2, log.Count(e => e.Method == ActionLogEntry.RestoreMethod));
        Assert.Contains(log, e => e.Method == ActionLogEntry.RestoreMethod && !e.Success);
    }

    [Fact]
    public void Undo_IsOneShot_EmptyAfterTheBatchIsConsumed()
    {
        Queue(("C:\\t\\a.tmp", 10, "safe"));
        var service = NewService();

        service.Delete(null, permanent: false, confirmed: true);
        var undo = service.Undo();
        Assert.Single(undo.Results);

        var again = service.Undo();
        Assert.Empty(again.Results);
        Assert.Single(_platform.RestoreRequests);
    }

    [Fact]
    public void Undo_AfterRestart_ReturnsEmpty_AndNeverRequeuesOrRestores()
    {
        Queue(("C:\\t\\a.tmp", 10, "safe"), ("C:\\t\\b.tmp", 20, "safe"));
        var firstProcess = NewService();
        var deleted = firstProcess.Delete(null, permanent: false, confirmed: true);
        Assert.True(deleted.CanUndo);
        Assert.Empty(NewQueue().List().Entries);

        // Simulated host restart: a fresh service over the same queue + log, empty in-memory batch.
        var afterRestart = NewService();
        var undo = afterRestart.Undo();

        Assert.False(undo.CanUndo);
        Assert.Empty(undo.Results);
        Assert.Empty(_platform.RestoreRequests);
        Assert.Empty(NewQueue().List().Entries); // restored items are never re-queued

        // The delete stays in the durable action log; undo is honestly unavailable.
        var log = new ActionLog(_logPath).Read();
        Assert.Equal(2, log.Count);
        Assert.All(log, e => Assert.True(e.Success));
        Assert.All(log, e => Assert.Equal(ActionLogEntry.TrashMethod, e.Method));
    }

    [Fact]
    public void Undo_AfterAPermanentBatch_ReturnsEmpty_AndNeverRequeuesRestoredItems()
    {
        Queue(("C:\\t\\trash.tmp", 10, "safe"), ("C:\\t\\perm.iso", 5_000, "safe"));
        var service = NewService();

        var first = service.Delete(["C:\\t\\trash.tmp"], permanent: false, confirmed: true);
        Assert.True(first.CanUndo);
        var second = service.Delete(["C:\\t\\perm.iso"], permanent: true, confirmed: true);
        Assert.False(second.CanUndo);

        // The second batch replaced the first as "last batch"; a permanent batch is not restorable.
        var undo = service.Undo();
        Assert.Empty(undo.Results);
        Assert.Empty(_platform.RestoreRequests);
        Assert.Empty(NewQueue().List().Entries);

        var log = new ActionLog(_logPath).Read();
        Assert.Equal(2, log.Count);
        Assert.Contains(log, e => e.Method == ActionLogEntry.TrashMethod && e.Success);
        Assert.Contains(log, e => e.Method == ActionLogEntry.PermanentMethod && e.Success);
    }

    // --- action-log contract ---

    [Fact]
    public void Every_Deletion_Attempt_IsLogged_Success_Or_Failure()
    {
        _platform.MoveHandler = path => path.Contains("locked")
            ? TrashMoveResultItem.Fail(path, "fake: locked")
            : TrashMoveResultItem.Ok(path, @"\\FAKE-BIN\" + path);
        Queue(("C:\\t\\locked.tmp", 10, "safe"), ("C:\\t\\fine.tmp", 20, "safe"));
        var service = NewService();

        var result = service.Delete(null, permanent: false, confirmed: true);

        var log = new ActionLog(_logPath).Read();
        Assert.Equal(2, log.Count);
        var failure = Assert.Single(log, e => e.FullPath == "C:\\t\\locked.tmp");
        Assert.False(failure.Success);
        Assert.Equal(ActionLogEntry.TrashMethod, failure.Method);
        Assert.Null(failure.TrashDestination); // a failed move leaves nothing restorable
        var success = Assert.Single(log, e => e.FullPath == "C:\\t\\fine.tmp");
        Assert.True(success.Success);
        Assert.NotNull(success.TrashDestination);
        Assert.Equal("failed", Assert.Single(result.Results, r => r.Path == "C:\\t\\locked.tmp").Status);
    }

    [Fact]
    public void LogTail_ReturnsNewestLast_AndHonorsTheLimit()
    {
        var service = NewService();
        var log = new ActionLog(_logPath);
        for (var i = 0; i < 5; i++)
        {
            log.Append(new ActionLogEntry(
                DateTimeOffset.UtcNow.AddMinutes(i), $"C:\\t\\{i}.tmp", false, i,
                default, ActionLogEntry.TrashMethod, null, true, null));
        }

        Assert.Equal(5, service.LogTail().Count);
        var tail = service.LogTail(max: 2);
        Assert.Equal([.. Enumerable.Range(3, 2).Select(i => $"C:\\t\\{i}.tmp")], [.. tail.Select(e => e.FullPath)]);
    }
}
