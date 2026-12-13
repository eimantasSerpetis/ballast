using Ballast.Core.Scanning;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>Scan lifecycle of the service layer: start, double-start refusal (409), cancel, recent recording.</summary>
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

    private static void WaitUntil(Func<ScanStatus> status, ScanStatus target)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (status() != target && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }

        Assert.Equal(target, status());
    }

    [Fact]
    public void Start_Completes_RecordsRecent_BuildsSummary()
    {
        var recents = new List<string>();
        var host = new ScanHost((_, _, _) => CompletedResult("C:\\data"), recents.Add);

        Assert.True(host.TryStart("C:\\data"));
        Assert.Equal(ScanStatus.Running, host.Status);
        WaitUntil(() => host.Status, ScanStatus.Completed);

        Assert.Equal(["C:\\data"], recents);
        var summary = host.GetSummary();
        Assert.NotNull(summary);
        Assert.Equal("completed", summary.Status);
        Assert.Equal(1, summary.Files);
        Assert.Equal(1234, summary.TotalBytes);
        Assert.NotNull(host.LastResult);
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

        Assert.True(host.TryStart("C:\\slow"));
        Assert.False(host.TryStart("C:\\other"));

        block.Set();
        WaitUntil(() => host.Status, ScanStatus.Completed);
        Assert.True(host.TryStart("C:\\again"));
    }

    [Fact]
    public void Cancel_SetsCancelled_SummaryReportsCancelled()
    {
        using var block = new ManualResetEventSlim(false);
        var host = new ScanHost((_, _, ct) =>
        {
            // A runner that honours the token like the real scanner does.
            while (!ct.IsCancellationRequested && !block.IsSet)
            {
                Thread.Sleep(5);
            }

            return CompletedResult("C:\\slow", cancelled: ct.IsCancellationRequested);
        });

        Assert.True(host.TryStart("C:\\slow"));
        host.Cancel();
        WaitUntil(() => host.Status, ScanStatus.Cancelled);

        Assert.Equal("cancelled", host.GetSummary()!.Status);
    }

    [Fact]
    public void Start_WithBlankPath_IsRefused()
    {
        var host = new ScanHost((_, _, _) => CompletedResult("C:\\x"));
        Assert.False(host.TryStart("  "));
        Assert.Equal(ScanStatus.Idle, host.Status);
    }

    [Fact]
    public void Snapshot_TracksProgressCounters()
    {
        var host = new ScanHost((_, progress, _) =>
        {
            progress.Report(new ScanProgress(Files: 5, Bytes: 100, DirectoriesDiscovered: 2, DirectoriesPending: 1, Errors: 0, CurrentDirectory: "C:\\data\\a"));
            return CompletedResult("C:\\data");
        });

        Assert.True(host.TryStart("C:\\data"));
        WaitUntil(() => host.Status, ScanStatus.Completed);

        var snapshot = host.GetSnapshot();
        Assert.Equal("completed", snapshot.Status);
        Assert.Equal(5, snapshot.Files);
        Assert.Equal(100, snapshot.Bytes);
        Assert.Null(snapshot.CurrentDirectory); // frozen on the final snapshot
        Assert.True(snapshot.ElapsedSeconds >= 0);
    }

    [Fact]
    public void ThrowingRunner_BecomesFailedStatus()
    {
        var host = new ScanHost((_, _, _) => throw new InvalidOperationException("boom"));
        Assert.True(host.TryStart("C:\\x"));
        WaitUntil(() => host.Status, ScanStatus.Failed);
        Assert.Equal("failed", host.GetSummary()!.Status);
        Assert.Equal("boom", host.GetSummary()!.ErrorMessage);
    }
}
