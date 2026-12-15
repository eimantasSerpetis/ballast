using Ballast.Core.Scanning;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Session lifecycle of the service layer: start → id, double-start refusal (409),
/// cancel, completion summary, unknown-id 404s, finished callback (history hook),
/// and the 3-tree retention eviction.
/// </summary>
public sealed class ScanHostTests
{
    private static ScanResult CompletedResult(string rootPath, bool cancelled = false)
    {
        var fs = new FakeFs();
        fs.AddDirectory(rootPath);
        fs.AddFile($"{rootPath}\\f.bin", 1234);
        var result = Scanner.Scan(fs, rootPath);
        Assert.True(result.Completed);
        return new ScanResult
        {
            Root = result.Root,
            Errors = result.Errors,
            Statistics = result.Statistics,
            Cancelled = cancelled,
        };
    }

    private static void WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }

        Assert.True(condition());
    }

    [Fact]
    public void Start_ReturnsSession_Completes_RecordsRecent_FiresFinished()
    {
        var recents = new List<string>();
        var finished = new List<ScanSession>();
        var host = new ScanHost((_, _, _) => CompletedResult("C:\\data"), recents.Add, finished.Add);

        var session = host.TryStart("C:\\data");
        Assert.NotNull(session);
        Assert.NotEqual(string.Empty, session.Id);
        // The fast runner may complete before we even look, so Running is not asserted here.
        WaitUntil(() => host.Get(session.Id)!.Status == ScanStatus.Completed);

        Assert.Equal(["C:\\data"], recents);
        var done = host.Get(session.Id)!;
        Assert.Equal(1, done.Files);
        Assert.Equal(0, done.Folders); // the root itself is not counted as a child folder
        Assert.Equal(1234, done.Bytes);
        Assert.NotNull(done.Result);
        Assert.Equal("completed", host.GetSummary(session.Id)!.Status);
        Assert.Single(finished);
        Assert.Equal(session.Id, finished[0].Id);
    }

    [Fact]
    public void DoubleStart_IsRefused_WhileRunning()
    {
        using var block = new ManualResetEventSlim(false);
        var host = new ScanHost((_, _, _) =>
        {
            block.Wait(TimeSpan.FromSeconds(5));
            return CompletedResult("C:\\slow");
        });

        var first = host.TryStart("C:\\slow");
        Assert.NotNull(first);
        Assert.Null(host.TryStart("C:\\other")); // HTTP 409

        block.Set();
        WaitUntil(() => host.Get(first.Id)!.Status == ScanStatus.Completed);
        Assert.NotNull(host.TryStart("C:\\again"));
    }

    [Fact]
    public void Cancel_MarksSessionCancelled_AndFiresFinished()
    {
        using var block = new ManualResetEventSlim(false);
        var finished = new List<ScanSession>();
        var host = new ScanHost((_, _, ct) =>
        {
            // A runner that honours the token like the real scanner does.
            while (!ct.IsCancellationRequested && !block.IsSet)
            {
                Thread.Sleep(5);
            }

            return CompletedResult("C:\\slow", cancelled: ct.IsCancellationRequested);
        }, onFinished: finished.Add);

        var session = host.TryStart("C:\\slow");
        Assert.NotNull(session);
        Assert.True(host.Cancel(session.Id));
        WaitUntil(() => host.Get(session.Id)!.Status == ScanStatus.Cancelled);

        Assert.Equal("cancelled", host.GetSummary(session.Id)!.Status);
        Assert.Single(finished);
        Assert.Equal(ScanStatus.Cancelled, finished[0].Status);
    }

    [Fact]
    public void Cancel_AndProgress_AndSummary_UnknownIds_AreRefused()
    {
        var host = new ScanHost((_, _, _) => CompletedResult("C:\\x"));
        Assert.False(host.Cancel("nope"));
        Assert.Null(host.Get("nope"));
        Assert.Null(host.GetSummary("nope"));
    }

    [Fact]
    public void Cancel_AfterCompletion_IsRefused()
    {
        var host = new ScanHost((_, _, _) => CompletedResult("C:\\x"));
        var session = host.TryStart("C:\\x");
        Assert.NotNull(session);
        WaitUntil(() => host.Get(session.Id)!.Status == ScanStatus.Completed);
        Assert.False(host.Cancel(session.Id));
    }

    [Fact]
    public void Start_WithBlankPath_IsRefused()
    {
        var host = new ScanHost((_, _, _) => CompletedResult("C:\\x"));
        Assert.Null(host.TryStart("  "));
    }

    [Fact]
    public void Snapshot_TracksProgressCounters_ThenFreezesAtSummary()
    {
        using var block = new ManualResetEventSlim(false);
        var host = new ScanHost((_, progress, _) =>
        {
            progress.Report(new ScanProgress(Files: 5, Bytes: 100, DirectoriesDiscovered: 2, DirectoriesPending: 1, Errors: 0, CurrentDirectory: "C:\\data\\a"));
            block.Wait(TimeSpan.FromSeconds(5)); // keep the scan running until we read the snapshot
            return CompletedResult("C:\\data");
        });

        var session = host.TryStart("C:\\data");
        Assert.NotNull(session);
        WaitUntil(() => host.GetSnapshot(session.Id).Files == 5); // live counters from progress

        block.Set();
        WaitUntil(() => host.Get(session.Id)!.Status == ScanStatus.Completed);

        var snapshot = host.GetSnapshot(session.Id);
        Assert.Equal("completed", snapshot.Status);
        Assert.Equal(1, snapshot.Files); // frozen at the session summary
        Assert.Equal(1234, snapshot.Bytes);
        Assert.Null(snapshot.CurrentDirectory); // frozen on the final snapshot
        Assert.True(snapshot.ElapsedSeconds >= 0);
    }

    [Fact]
    public void ThrowingRunner_BecomesFailedStatus_WithErrorMessage()
    {
        var finished = new List<ScanSession>();
        var host = new ScanHost((_, _, _) => throw new InvalidOperationException("boom"), onFinished: finished.Add);
        var session = host.TryStart("C:\\x");
        Assert.NotNull(session);
        WaitUntil(() => host.Get(session.Id)!.Status == ScanStatus.Failed);

        var summary = host.GetSummary(session.Id)!;
        Assert.Equal("failed", summary.Status);
        Assert.Equal("boom", summary.ErrorMessage);
        // The finished callback fires for every terminal status; the history layer in
        // Program.cs filters to completion and cancel only.
        Assert.Equal(ScanStatus.Failed, finished.Single().Status);
    }

    [Fact]
    public void Retention_KeepsLastThreeCompletedTrees_EvictsOldest()
    {
        var host = new ScanHost((path, _, _) => CompletedResult(path));
        var ids = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            var target = $"C:\\scan{i}";
            var session = host.TryStart(target);
            Assert.NotNull(session);
            ids.Add(session.Id);
            WaitUntil(() => host.Get(session.Id)!.Status == ScanStatus.Completed);
        }

        Assert.Null(host.Get(ids[0])!.Result);           // oldest tree evicted
        Assert.NotNull(host.Get(ids[1])!.Result);
        Assert.NotNull(host.Get(ids[2])!.Result);
        Assert.NotNull(host.Get(ids[3])!.Result);
        // Metadata stays addressable even after tree eviction.
        Assert.Equal(ScanStatus.Completed, host.Get(ids[0])!.Status);
        Assert.Equal(1, host.Get(ids[0])!.Files);
    }

    [Fact]
    public void ListFinished_IsNewestFirst_TerminalOnly_WithHasTree()
    {
        using var block = new ManualResetEventSlim(false);
        var host = new ScanHost((_, _, ct) =>
        {
            while (!ct.IsCancellationRequested && !block.IsSet)
            {
                Thread.Sleep(5);
            }

            return CompletedResult("C:\\slow", cancelled: ct.IsCancellationRequested);
        });

        // One cancelled, then two completed scans.
        var cancelled = host.TryStart("C:\\a");
        Assert.NotNull(cancelled);
        host.Cancel(cancelled.Id);
        WaitUntil(() => host.Get(cancelled.Id)!.Status == ScanStatus.Cancelled);
        block.Set();

        var second = host.TryStart("C:\\b");
        Assert.NotNull(second);
        WaitUntil(() => host.Get(second.Id)!.Status == ScanStatus.Completed);
        var third = host.TryStart("C:\\c");
        Assert.NotNull(third);
        WaitUntil(() => host.Get(third.Id)!.Status == ScanStatus.Completed);

        var finished = host.Store.ListFinished();
        Assert.Equal([third.Id, second.Id, cancelled.Id], finished.Select(s => s.Id));
        Assert.All(finished, s => Assert.NotEqual(ScanStatus.Running, s.Status));
        // Completed sessions kept their tree; the cancelled one keeps its partial tree
        // (only failed scans carry none — ScanHost.Finish).
        Assert.True(finished.Single(s => s.Id == third.Id).Result is not null);
        Assert.True(finished.Single(s => s.Id == cancelled.Id).Result is not null);
    }
    [Fact]
    public void HydratePersisted_RegistersHistoryRows_WithLazyTrees_AndListOrderKeepsLiveFirst()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"ballast-hydrate-{Guid.NewGuid():N}");
        try
        {
            var trees = new ScanTreeStore(directory);
            trees.Save("persisted-1", SmallResult());
            var history = new List<HistoryEntry>
            {
                new(@"C:\persisted", DateTimeOffset.UtcNow, 10, "completed", 1, 1, 1234, "persisted-1", "persisted-1.json.gz"),
                new(@"C:\evicted", DateTimeOffset.UtcNow, 10, "completed", 1, 1, 5, "persisted-2", "missing.json.gz"),
                new(@"C:\legacy", DateTimeOffset.UtcNow, 10, "completed", 1, 1, 5, null, null),
            };

            var host = new ScanHost((_, _, _) => SmallResult());
            var live = host.TryStart(@"C:\live")!;
            WaitUntil(() => host.Get(live.Id)!.Status == ScanStatus.Completed);

            host.HydratePersisted(history, trees);
            host.HydratePersisted(history, trees); // idempotent: existing ids short-circuit

            var finished = host.Store.ListFinished();
            Assert.Equal([live.Id, "persisted-1"], finished.Select(s => s.Id));
            var hydrated = finished.Single(s => s.Id == "persisted-1");
            Assert.Equal(ScanStatus.Completed, hydrated.Status);
            Assert.Equal(1234, hydrated.Bytes);
            // hasTree is known without loading; loading happens on first Result access.
            Assert.True(hydrated.HasTree);
            Assert.Equal(@"C:\root", hydrated.Result!.Root.FullPath);
            Assert.Equal(1234, hydrated.Result.Root.TotalSize);
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { /* temp cleanup */ }
        }
    }

    [Fact]
    public void HydratePersisted_EvictedInMemoryTree_FallsBackToLazyLoad()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"ballast-hydrate-{Guid.NewGuid():N}");
        try
        {
            var trees = new ScanTreeStore(directory);
            var history = new List<HistoryEntry>();
            for (var i = 1; i <= 3; i++)
            {
                trees.Save($"old-{i}", SmallResult());
                history.Add(new HistoryEntry(
                    $@"C:\old{i}", DateTimeOffset.UtcNow, 1, "completed", 1, 1, 1, $"old-{i}", $"old-{i}.json.gz"));
            }

            var host = new ScanHost((_, _, _) => SmallResult());
            host.HydratePersisted(history, trees);
            var oldest = host.Get("old-1")!;
            Assert.True(oldest.HasTree);
            Assert.NotNull(oldest.Result); // first access loads from the persisted file

            // Two more finished scans + retention cap 3: the oldest loaded trees are evicted
            // in memory, but the persisted-tree loader stays attached — a reopen still works.
            var run2 = host.TryStart(@"C:\live2");
            Assert.NotNull(run2);
            WaitUntil(() => host.Get(run2.Id)!.Status == ScanStatus.Completed);
            var run3 = host.TryStart(@"C:\live3");
            Assert.NotNull(run3);
            WaitUntil(() => host.Get(run3.Id)!.Status == ScanStatus.Completed);
            Assert.True(oldest.HasTree);
            Assert.NotNull(oldest.Result); // lazily re-hydrates from the persisted file
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { /* temp cleanup */ }
        }
    }

    private static ScanResult SmallResult()
    {
        var fs = new FakeFs();
        fs.AddDirectory(@"C:\root");
        fs.AddFile(@"C:\root\file.txt", 1234);
        var result = Scanner.Scan(fs, @"C:\root");
        Assert.True(result.Completed);
        return result;
    }
}
