using System.Diagnostics;
using Ballast.Core.Scanning;

namespace Ballast.Core.Tests;

public class ScannerProgressTests
{
    private sealed class CollectingSink : IProgress<ScanProgress>
    {
        private readonly object _gate = new();
        public List<ScanProgress> Items { get; } = [];

        public void Report(ScanProgress value)
        {
            lock (_gate)
            {
                Items.Add(value);
            }
        }
    }

    [Fact]
    public void Scan_ReportsProgress_MonotonicAndFinalSnapshot()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/a.txt", 100);
        fs.AddFile("C:/root/sub/b.bin", 50);
        fs.AddFile("C:/root/sub/inner/c.bin", 25);

        var sink = new CollectingSink();
        var result = Scanner.Scan(fs, "C:\\root", new ScannerOptions { WorkerCount = 1 }, sink);

        Assert.True(sink.Items.Count >= 2, "expected at least one progress report plus the final snapshot");

        long lastFiles = 0;
        long lastBytes = 0;
        foreach (var item in sink.Items[..^1])
        {
            Assert.True(item.Files >= lastFiles, "file count must never decrease");
            Assert.True(item.Bytes >= lastBytes, "byte count must never decrease");
            Assert.NotNull(item.CurrentDirectory);
            lastFiles = item.Files;
            lastBytes = item.Bytes;
        }

        var final = sink.Items[^1];
        Assert.Null(final.CurrentDirectory);
        Assert.Equal(result.Statistics.Files, final.Files);
        Assert.Equal(result.Root.TotalSize, final.Bytes);
        Assert.Equal(0, final.DirectoriesPending);
        Assert.Equal(result.Statistics.Errors, final.Errors);
    }

    [Fact]
    public async Task Scan_CancelledMidScan_FinalSnapshotStillArrives()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/a.txt", 100);

        var started = new SemaphoreSlim(0, 1);
        var release = new SemaphoreSlim(0, 1);
        fs.OnReadDirectory = path =>
        {
            if (path == "C:\\root")
            {
                started.Release();
                // Hold the worker briefly so cancellation lands while the scan is running.
                release.Wait(TimeSpan.FromSeconds(5));
            }
        };

        using var cts = new CancellationTokenSource();
        var sink = new CollectingSink();
        var scanTask = Task.Run(() =>
            Scanner.Scan(fs, "C:\\root", new ScannerOptions { WorkerCount = 1 }, sink, cts.Token));

        Assert.True(started.Wait(TimeSpan.FromSeconds(5)), "scan never started reading");
        await cts.CancelAsync();
        release.Release();
        var result = await scanTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(result.Cancelled);
        Assert.Single(sink.Items, i => i.CurrentDirectory is null);
    }

    [Fact]
    public void Scan_ManyDirectories_ProgressIsTimeThrottled_FinalSnapshotExact()
    {
        var fs = new FakeFileSystem();
        for (var i = 0; i < 2000; i++)
        {
            fs.AddFile($"C:/root/dir{i:0000}/f.bin", i + 1);
        }

        var interval = TimeSpan.FromMilliseconds(1);
        var sink = new CollectingSink();
        var stopwatch = Stopwatch.StartNew();
        var result = Scanner.Scan(
            fs,
            "C:\\root",
            new ScannerOptions { WorkerCount = 4, ProgressInterval = interval },
            sink);
        stopwatch.Stop();

        Assert.True(result.Completed);
        var maxReports = (int)(stopwatch.Elapsed.TotalMilliseconds / interval.TotalMilliseconds) + 3;
        Assert.True(
            sink.Items.Count <= maxReports,
            $"expected <= {maxReports} reports, got {sink.Items.Count}");
        Assert.True(sink.Items.Count < 2000, "progress must be throttled below one report per directory");

        var final = sink.Items[^1];
        Assert.Null(final.CurrentDirectory);
        Assert.Equal(result.Statistics.Files, final.Files);
        Assert.Equal(result.Root.TotalSize, final.Bytes);
        Assert.Equal(result.Statistics.Directories, final.DirectoriesDiscovered);
        Assert.Equal(0, final.DirectoriesPending);
        Assert.Equal(result.Statistics.Errors, final.Errors);
    }

    [Fact]
    public void Scan_ThrottledProgress_ResultParityWithSameFakeTree()
    {
        static FakeFileSystem BuildTree()
        {
            var fs = new FakeFileSystem();
            fs.AddFile("C:/root/a.txt", 100);
            fs.AddFile("C:/root/sub/b.bin", 50);
            fs.AddFile("C:/root/sub/inner/c.bin", 25);
            fs.AddFile("C:/root/denied/secret.bin", 999);
            fs.Deny("C:/root/denied");
            fs.AddReparseDirectory("C:/root/jlink");
            fs.AddFile("C:/root/jlink/mirror.bin", 500);
            return fs;
        }

        var baseline = Scanner.Scan(
            BuildTree(),
            "C:\\root",
            new ScannerOptions { WorkerCount = 1 });
        var throttled = Scanner.Scan(
            BuildTree(),
            "C:\\root",
            new ScannerOptions { WorkerCount = 4, ProgressInterval = TimeSpan.Zero });

        Assert.True(baseline.Completed);
        Assert.True(throttled.Completed);
        Assert.Equal(baseline.Root.TotalSize, throttled.Root.TotalSize);
        Assert.Equal(baseline.Statistics, throttled.Statistics);
        Assert.Equal(baseline.Errors, throttled.Errors);
        AssertSameTree(baseline.Root, throttled.Root);
    }

    [Fact]
    public async Task Scan_CancelWhileWorkersIdleBlocked_ReturnsPromptly()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/hold/a.bin", 10);
        fs.AddFile("C:/root/other/b.bin", 20);
        using var holding = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        fs.OnReadDirectory = path =>
        {
            if (path == "C:\\root\\hold")
            {
                holding.Set();
                release.Wait(TimeSpan.FromSeconds(5));
            }
        };

        using var cts = new CancellationTokenSource();
        var scanTask = Task.Run(() => Scanner.Scan(
            fs, "C:\\root", new ScannerOptions { WorkerCount = 4 }, progress: null, cts.Token));
        Assert.True(holding.Wait(TimeSpan.FromSeconds(5)), "scan never reached the held directory");
        // Give the remaining workers time to drain the other directory and block idle on the queue.
        Thread.Sleep(50);

        var stopwatch = Stopwatch.StartNew();
        await cts.CancelAsync();
        release.Set();
        var result = await scanTask.WaitAsync(TimeSpan.FromSeconds(2));
        stopwatch.Stop();

        Assert.True(result.Cancelled);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2));
    }

    private static void AssertSameTree(SizeNode expected, SizeNode actual)
    {
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.FullPath, actual.FullPath);
        Assert.Equal(expected.IsDirectory, actual.IsDirectory);
        Assert.Equal(expected.IsReparsePoint, actual.IsReparsePoint);
        Assert.Equal(expected.TotalSize, actual.TotalSize);
        Assert.Equal(expected.IsComplete, actual.IsComplete);
        Assert.Equal(expected.HasErrors, actual.HasErrors);
        Assert.Equal(expected.Children.Count, actual.Children.Count);
        for (var i = 0; i < expected.Children.Count; i++)
        {
            AssertSameTree(expected.Children[i], actual.Children[i]);
        }
    }
}
