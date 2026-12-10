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
}
