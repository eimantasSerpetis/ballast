using Ballast.App.ViewModels;
using Ballast.Core.Cleanup;
using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Xunit;

namespace Ballast.App.Tests;

/// <summary>
/// Queue tab end-to-end on the scriptable fake platform: review breakdowns, the
/// permanent-section gate, the protected-path re-check, per-item undo failures,
/// and the action-log contract (every attempt logged).
/// </summary>
public sealed class QueueTabViewModelTests : IDisposable
{
    private readonly string _logDir = Path.Combine(
        Path.GetTempPath(), $"ballast-queue-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_logDir, recursive: true);
        }
        catch
        {
            // best-effort cleanup of our own temp dir
        }
    }

    private QueueTabViewModel CreateQueue(FakePlatformServices platform)
        => new(platform, platform, new ImmediateDispatcher(),
            Path.Combine(_logDir, "actions.jsonl"));

    private static CleanupEntry File(string path, long bytes, SuggestionRisk risk = SuggestionRisk.Safe) =>
        new(path, false, bytes, "rule", "Rule", risk);

    /// <summary>Spins until the condition holds; deletion runs on a background task.</summary>
    private static void WaitFor(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }

        Assert.True(condition(), $"timed out waiting for {what}");
    }

    [Fact]
    public void Review_Shows_Risk_Breakdown_And_Totals()
    {
        var review = new ReviewViewModel(
        [
            File(@"C:\t\a.tmp", 100, SuggestionRisk.Safe),
            File(@"C:\t\b.log", 200, SuggestionRisk.Review),
            File(@"C:\t\c.dat", 50, SuggestionRisk.Risky),
        ], _ => new TrashQuota(@"C:\", CapacityBytes: long.MaxValue, UsedBytes: 0));

        Assert.Equal(3, review.TrashItems.Count);
        Assert.Empty(review.PermanentItems);
        Assert.False(review.HasPermanentItems);
        Assert.Contains("3 items, 350 B", review.TotalsText, StringComparison.Ordinal);
        Assert.Contains("safe: 1 (100 B)", review.TotalsText, StringComparison.Ordinal);
        Assert.Contains("review: 1 (200 B)", review.TotalsText, StringComparison.Ordinal);
        Assert.Contains("risky: 1 (50 B)", review.TotalsText, StringComparison.Ordinal);
        Assert.Contains("3 item(s), 350 B", review.TrashTotalsText, StringComparison.Ordinal);
    }

    [Fact]
    public void Oversized_Item_IsOnlyInThePermanentSection_AndTheTrashConfirmCannotDeleteIt()
    {
        var platform = new FakePlatformServices
        {
            QuotaForVolume = root => new TrashQuota(root, CapacityBytes: 1_000, UsedBytes: 0),
        };
        var queue = CreateQueue(platform);
        queue.AddEntries([File(@"C:\t\small.tmp", 10), File(@"C:\t\big.iso", 5_000)]);

        queue.ReviewCommand.Execute(null);
        var review = queue.Review!;
        Assert.True(review.HasPermanentItems);
        Assert.Contains(review.PermanentItems, i => i.Entry.FullPath == @"C:\t\big.iso");
        Assert.DoesNotContain(review.PermanentItems, i => i.Entry.FullPath == @"C:\t\small.tmp");
        Assert.DoesNotContain(review.TrashItems, i => i.Entry.FullPath == @"C:\t\big.iso");

        // The normal trash confirm deletes only the trash section.
        review.DeleteToTrashCommand.Execute(null);
        WaitFor(() => queue.IsDone, "trash deletion");
        Assert.Equal(["C:\\t\\small.tmp"], platform.TrashedPaths);
        Assert.DoesNotContain(@"C:\t\big.iso", platform.TrashedPaths);
        Assert.DoesNotContain(@"C:\t\big.iso", platform.PermanentDeletes);
    }

    [Fact]
    public void PermanentDeletion_HappensOnlyAfterTheCheckbox_AndLogsAsPermanent()
    {
        var platform = new FakePlatformServices
        {
            QuotaForVolume = root => new TrashQuota(root, CapacityBytes: 1_000, UsedBytes: 0),
        };
        var queue = CreateQueue(platform);
        queue.AddEntries([File(@"C:\t\big.iso", 5_000)]);

        queue.ReviewCommand.Execute(null);
        var review = queue.Review!;
        Assert.False(review.DeletePermanentlyCommand.CanExecute(null));

        review.IsPermanentConfirmed = true;
        Assert.True(review.DeletePermanentlyCommand.CanExecute(null));
        review.DeletePermanentlyCommand.Execute(null);
        WaitFor(() => queue.IsDone, "permanent deletion");

        Assert.Equal(["C:\\t\\big.iso"], platform.PermanentDeletes);
        Assert.Empty(platform.TrashedPaths);
        var log = new ActionLog(queue.ActionLogPath).Read();
        var entry = Assert.Single(log);
        Assert.Equal(ActionLogEntry.PermanentMethod, entry.Method);
        Assert.False(entry.IsRestorable);
    }

    [Fact]
    public void PermanentButton_StayDisabledWithoutPermanentItems_EvenWhenConfirmed()
    {
        var review = new ReviewViewModel(
            [File(@"C:\t\a.tmp", 1)],
            _ => new TrashQuota(@"C:\", CapacityBytes: long.MaxValue, UsedBytes: 0));
        review.IsPermanentConfirmed = true;
        Assert.False(review.DeletePermanentlyCommand.CanExecute(null));
    }

    [Fact]
    public void Protected_ReCheck_Blocks_An_Entry_Injected_PostReview()
    {
        var platform = new FakePlatformServices { Protected = [] };
        var queue = CreateQueue(platform);
        queue.AddEntries([File(@"C:\tmp\pocket", 5), File(@"C:\t\ok.tmp", 1)]);

        queue.ReviewCommand.Execute(null);
        // The path sneaks in (or becomes protected) after the review was built:
        platform.Protected = [@"C:\tmp\pocket"];
        queue.Review!.DeleteToTrashCommand.Execute(null);
        WaitFor(() => queue.IsDone, "deletion with re-check");

        var blocked = Assert.Single(queue.Results, r => r.Result.Entry.FullPath == @"C:\tmp\pocket");
        Assert.Equal(CleanupItemStatus.BlockedProtected, blocked.Result.Status);
        Assert.True(blocked.IsFailure);
        Assert.DoesNotContain(@"C:\tmp\pocket", platform.TrashedPaths);
        Assert.Equal(["C:\\t\\ok.tmp"], platform.TrashedPaths);

        var log = new ActionLog(queue.ActionLogPath).Read();
        var blockedEntry = Assert.Single(log, e => e.FullPath == @"C:\tmp\pocket");
        Assert.False(blockedEntry.Success);
        Assert.Null(blockedEntry.TrashDestination);
    }

    [Fact]
    public void Undo_Reports_Per_Item_Failures_And_Reduces_The_Freed_Total()
    {
        var platform = new FakePlatformServices
        {
            RestoreHandler = destination => destination.Contains("fail")
                ? new RestoreResult(destination, null, "original path is occupied")
                : new RestoreResult(destination, destination.Replace("\\\\FAKE-BIN\\", "C:\\"), null),
        };
        var queue = CreateQueue(platform);
        queue.AddEntries([File(@"C:\t\fail.txt", 10), File(@"C:\t\fine.txt", 20)]);

        queue.ReviewCommand.Execute(null);
        queue.Review!.DeleteToTrashCommand.Execute(null);
        WaitFor(() => queue.IsDone, "deletion");
        Assert.True(queue.HasUndoableItems);
        Assert.Equal(2, queue.Results.Count(r => !r.IsFailure));

        queue.UndoCommand.Execute(null);
        WaitFor(() => !queue.HasUndoableItems, "undo");

        var restoreRows = queue.Results.Skip(2).ToList();
        Assert.Equal(2, restoreRows.Count);
        var failed = Assert.Single(restoreRows, r => r.IsFailure);
        Assert.Equal(@"C:\t\fail.txt", failed.PathText);
        Assert.Contains("occupied", failed.ErrorText, StringComparison.Ordinal);
        Assert.Contains(restoreRows, r => !r.IsFailure && r.Result.Status == CleanupItemStatus.Restored);

        var log = new ActionLog(queue.ActionLogPath).Read();
        Assert.Equal(2, log.Count(e => e.Method == ActionLogEntry.RestoreMethod));
        Assert.Contains(log, e => e.Method == ActionLogEntry.RestoreMethod && !e.Success);
    }

    [Fact]
    public void Every_Deletion_Attempt_IsLogged_Success_Or_Failure()
    {
        var platform = new FakePlatformServices
        {
            MoveHandler = path => path.Contains("locked")
                ? TrashMoveResultItem.Fail(path, "fake: locked")
                : TrashMoveResultItem.Ok(path, @"\\FAKE-BIN\" + path),
        };
        var queue = CreateQueue(platform);
        queue.AddEntries([File(@"C:\t\locked.tmp", 10), File(@"C:\t\fine.tmp", 20)]);

        queue.ReviewCommand.Execute(null);
        queue.Review!.DeleteToTrashCommand.Execute(null);
        WaitFor(() => queue.IsDone, "deletion");

        var log = new ActionLog(queue.ActionLogPath).Read();
        Assert.Equal(2, log.Count);
        var failure = Assert.Single(log, e => e.FullPath == @"C:\t\locked.tmp");
        Assert.False(failure.Success);
        Assert.Equal(ActionLogEntry.TrashMethod, failure.Method);
        Assert.Null(failure.TrashDestination); // a failed move leaves nothing restorable
        var success = Assert.Single(log, e => e.FullPath == @"C:\t\fine.tmp");
        Assert.True(success.Success);
        Assert.NotNull(success.TrashDestination);
    }
}
