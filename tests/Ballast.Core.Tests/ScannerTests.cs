using Ballast.Core.Scanning;

namespace Ballast.Core.Tests;

public class ScannerTests
{
    private static ScanResult Scan(FakeFileSystem fs, string root = "C:\\root", int workers = 0) =>
        Scanner.Scan(fs, root, new ScannerOptions { WorkerCount = workers });

    [Fact]
    public void Scan_NestedTree_SumsMatchExpectation()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/a.txt", 100);
        fs.AddFile("C:/root/b.txt", 50);
        fs.AddFile("C:/root/sub/c.bin", 25);
        fs.AddFile("C:/root/sub/inner/deep.bin", 200);

        var result = Scan(fs);

        Assert.True(result.Completed);
        Assert.Equal(375, result.Root.TotalSize);
        Assert.Equal(150, result.Root.FileSize);
        var sub = Assert.Single(result.Root.Children, c => c.Name == "sub");
        Assert.Equal(225, sub.TotalSize);
        var inner = Assert.Single(sub.Children, c => c.Name == "inner");
        Assert.Equal(200, inner.TotalSize);
        Assert.Equal(4, result.Statistics.Files);
        Assert.Equal(2, result.Statistics.Directories);
        Assert.Equal(0, result.Statistics.Errors);
        AssertAllCompleteNodesMatchSum(result.Root);
    }

    [Fact]
    public void Scan_FilesAtRootOnly_Aggregates()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/one.bin", 1);
        fs.AddFile("C:/root/two.bin", 2);

        var result = Scan(fs);

        Assert.True(result.Completed);
        Assert.Equal(3, result.Root.TotalSize);
        Assert.Equal(2, result.Statistics.Files);
        Assert.Equal(0, result.Statistics.Directories);
    }

    [Fact]
    public void Scan_EmptyDir_ZeroTotalPresent()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/a.txt", 10);
        fs.AddDirectory("C:/root/empty");

        var result = Scan(fs);

        var empty = Assert.Single(result.Root.Children, c => c.Name == "empty");
        Assert.True(empty.IsDirectory);
        Assert.True(empty.IsComplete);
        Assert.Equal(0, empty.TotalSize);
        Assert.Empty(empty.Children);
        Assert.Equal(10, result.Root.TotalSize);
    }

    [Fact]
    public void Scan_ReparseDir_NotFollowed_NoDoubleCount()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/data/file.bin", 500);
        // Junction pointing at data; give it target-mirroring children so a
        // scanner that wrongly follows reparse points double-counts.
        fs.AddReparseDirectory("C:/root/jlink");
        fs.AddFile("C:/root/jlink/file.bin", 500);

        var result = Scan(fs);

        Assert.True(result.Completed);
        var link = Assert.Single(result.Root.Children, c => c.Name == "jlink");
        Assert.True(link.IsReparsePoint);
        Assert.Empty(link.Children);
        Assert.Equal(0, link.TotalSize);
        Assert.Equal(500, result.Root.TotalSize);
        Assert.Equal(1, result.Statistics.ReparsePoints);
    }

    [Fact]
    public async Task Scan_ReparseLoop_TerminatesWithoutHang()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/x.bin", 10);
        // loop -> loop -> loop: a scanner that follows reparse points recurses forever.
        fs.AddReparseDirectory("C:/root/loop");
        fs.AddReparseDirectory("C:/root/loop/loop");

        var result = await Task.Run(() => Scan(fs)).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(result.Completed);
        var loop = Assert.Single(result.Root.Children, c => c.Name == "loop");
        Assert.True(loop.IsReparsePoint);
        Assert.Empty(loop.Children);
        Assert.Equal(10, result.Root.TotalSize);
        Assert.Equal(10, SumTree(result.Root));
        // Inner reparse node is never observed because the outer one is not followed.
        Assert.Equal(1, result.Statistics.ReparsePoints);
    }

    [Fact]
    public void Scan_ReparseChain_NotFollowed()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/a.bin", 5);
        fs.AddReparseDirectory("C:/root/j1");
        fs.AddReparseDirectory("C:/root/j1/j2"); // never observed: j1 itself is not followed

        var result = Scan(fs);

        Assert.True(result.Completed);
        Assert.Equal(5, result.Root.TotalSize);
        Assert.Equal(1, result.Statistics.ReparsePoints);
        var j1 = Assert.Single(result.Root.Children, c => c.Name == "j1");
        Assert.Empty(j1.Children);
    }

    [Fact]
    public void Scan_ReparseFile_FlaggedAndCounted()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/real.bin", 100);
        fs.AddReparseFile("C:/root/link.bin", 0);

        var result = Scan(fs);

        var link = Assert.Single(result.Root.Children, c => c.Name == "link.bin");
        Assert.False(link.IsDirectory);
        Assert.True(link.IsReparsePoint);
        Assert.Equal(1, result.Statistics.ReparsePoints);
        Assert.Equal(100, result.Root.TotalSize);
    }

    [Fact]
    public void Scan_AccessDenied_Collected_ScanContinues()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/ok/file.bin", 100);
        fs.AddFile("C:/root/denied/secret.bin", 999);
        fs.Deny("C:/root/denied");

        var result = Scan(fs);

        Assert.True(result.Completed);
        var error = Assert.Single(result.Errors);
        Assert.Equal(ScanErrorKind.AccessDenied, error.Kind);
        Assert.Equal("C:\\root\\denied", error.Path);
        Assert.Equal(1, result.Statistics.Errors);
        var denied = Assert.Single(result.Root.Children, c => c.Name == "denied");
        Assert.True(denied.HasErrors);
        Assert.Equal(0, denied.TotalSize);
        Assert.Equal(100, result.Root.TotalSize);
    }

    [Fact]
    public void Scan_VanishedDir_CollectedAsNotFound_ScanContinues()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/ok/file.bin", 100);
        fs.AddFile("C:/root/vanishing/x.bin", 50);
        fs.MakeMissing("C:/root/vanishing");

        var result = Scan(fs);

        Assert.True(result.Completed);
        var error = Assert.Single(result.Errors);
        Assert.Equal(ScanErrorKind.NotFound, error.Kind);
        Assert.Equal(100, result.Root.TotalSize);
    }

    [Fact]
    public void Scan_DeepNesting_CompletesWithCorrectTotals()
    {
        var fs = new FakeFileSystem();
        var path = "C:/root";
        long expected = 0;
        for (var i = 0; i < 300; i++)
        {
            path += $"/d{i}";
            fs.AddFile(path + "/f.bin", i + 1);
            expected += i + 1;
        }

        var result = Scan(fs);

        Assert.True(result.Completed);
        Assert.Equal(expected, result.Root.TotalSize);
        AssertAllCompleteNodesMatchSum(result.Root);
    }

    [Fact]
    public void Scan_UnicodeNames_Preserved()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/café.txt", 10);
        fs.AddFile("C:/root/日本語/ファイル.bin", 20);
        fs.AddFile("C:/root/emoji 😀.dat", 30);

        var result = Scan(fs);

        Assert.True(result.Completed);
        Assert.Equal(60, result.Root.TotalSize);
        Assert.Contains(result.Root.Children, c => c.Name == "café.txt");
        Assert.Contains(result.Root.Children, c => c.Name == "emoji 😀.dat");
        var jp = Assert.Single(result.Root.Children, c => c.Name == "日本語");
        Assert.Contains(jp.Children, c => c.Name == "ファイル.bin");
    }

    [Fact]
    public async Task Scan_CancelMidScan_StopsPromptly_PartialTreeConsistent()
    {
        var fs = new FakeFileSystem();
        for (var i = 0; i < 2000; i++)
        {
            fs.AddFile($"C:/root/dir{i:0000}/file.bin", 10);
        }

        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        var reads = 0;
        fs.OnReadDirectory = _ =>
        {
            // Block the single worker on its second directory read.
            if (Interlocked.Increment(ref reads) == 2)
            {
                started.Set();
                release.Wait(TimeSpan.FromSeconds(5));
            }
        };

        using var cts = new CancellationTokenSource();
        var task = Task.Run(() => Scanner.Scan(
            fs, "C:\\root", new ScannerOptions { WorkerCount = 1 }, progress: null, cts.Token));

        Assert.True(started.Wait(TimeSpan.FromSeconds(5)), "scan never started reading");
        cts.Cancel();
        release.Set();

        var result = await task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(result.Cancelled);
        Assert.False(result.Completed);
        // Completed subtrees must still aggregate exactly: the blocked worker finished
        // its in-flight directory before observing the cancel.
        AssertAllCompleteNodesMatchSum(result.Root);
        Assert.Contains(result.Root.Children, c => c.IsComplete && c.TotalSize == 10);
    }

    [Fact]
    public void Scan_CancelBeforeStart_ReturnsImmediatelyCancelled()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/a.bin", 1);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = Scanner.Scan(fs, "C:\\root", ScannerOptions.Default, progress: null, cts.Token);

        Assert.True(result.Cancelled);
    }

    [Fact]
    public void Scan_WorkerCounts_ProduceIdenticalResults()
    {
        var fs1 = new FakeFileSystem();
        var fs8 = new FakeFileSystem();
        foreach (var fs in new[] { fs1, fs8 })
        {
            for (var i = 0; i < 100; i++)
            {
                fs.AddFile($"C:/root/dir{i:0000}/a.bin", i + 1);
                fs.AddFile($"C:/root/dir{i:0000}/b.bin", 2 * (i + 1));
            }
        }

        var single = Scan(fs1, workers: 1);
        var multi = Scan(fs8, workers: 8);

        Assert.Equal(single.Root.TotalSize, multi.Root.TotalSize);
        Assert.Equal(single.Statistics, multi.Statistics);
        Assert.Equal(single.Errors.Count, multi.Errors.Count);
    }

    [Fact]
    public void Scan_RootNotFound_ReportedAsError()
    {
        var fs = new FakeFileSystem();

        var result = Scan(fs, "C:\\does-not-exist");

        Assert.Equal(1, result.Statistics.Errors);
        var error = Assert.Single(result.Errors);
        Assert.Equal(ScanErrorKind.NotFound, error.Kind);
        Assert.True(result.Root.HasErrors);
        Assert.Equal(0, result.Root.TotalSize);
    }

    [Fact]
    public void Scan_RootAccessDenied_ReportedAsError()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/a.bin", 5);
        fs.Deny("C:/root");

        var result = Scan(fs);

        var error = Assert.Single(result.Errors);
        Assert.Equal(ScanErrorKind.AccessDenied, error.Kind);
        Assert.Equal(0, result.Root.TotalSize);
        Assert.True(result.Root.HasErrors);
    }

    [Fact]
    public void Scan_RootIsEmpty_CompletesWithZero()
    {
        var fs = new FakeFileSystem();
        fs.AddDirectory("C:/root");

        var result = Scan(fs);

        Assert.True(result.Completed);
        Assert.Equal(0, result.Root.TotalSize);
        Assert.Equal(0, result.Statistics.Errors);
    }

    [Fact]
    public void Scan_WindowsQuirk_Long_And_ReservedNames_Preserved()
    {
        var fs = new FakeFileSystem();
        var longDir = new string('d', 180);
        var longName = new string('f', 180) + ".txt";
        fs.AddFile("C:/root/日本語/café 😀.bin", 10);
        fs.AddFile("C:/root/trail./name .txt", 20);
        fs.AddDirectory("C:/root/dir ");
        fs.AddFile("C:/root/dir /inside.txt", 30);
        fs.AddFile("C:/root/CON", 40);
        fs.AddFile("C:/root/NUL.txt", 50);
        fs.AddFile("C:/root/PRN/COM1.log", 60);
        fs.AddFile($"C:/root/{longDir}/{longName}", 70);

        var result = Scan(fs);

        Assert.True(result.Completed);
        Assert.Equal(280, result.Root.TotalSize);
        Assert.Equal(7, result.Statistics.Files);
        Assert.Contains(result.Root.Children, c => c.Name == "日本語");
        Assert.Contains(result.Root.Children, c => c.Name == "trail.");
        Assert.Contains(result.Root.Children, c => c.Name == "dir ");
        Assert.Contains(result.Root.Children, c => c.Name == "CON");
        Assert.Contains(result.Root.Children, c => c.Name == "NUL.txt");
        var longNode = Assert.Single(result.Root.Children, c => c.Name == longDir);
        Assert.Equal(longName, Assert.Single(longNode.Children).Name);
        Assert.Equal($"C:\\root\\{longDir}\\{longName}", Assert.Single(longNode.Children).FullPath);
        var trail = Assert.Single(result.Root.Children, c => c.Name == "trail.");
        Assert.Equal("name .txt", Assert.Single(trail.Children).Name);
    }

    /// <summary>Every complete node's TotalSize must equal the sum of its file bytes.</summary>
    private static void AssertAllCompleteNodesMatchSum(SizeNode node)
    {
        if (node.IsComplete)
        {
            Assert.Equal(SumTree(node), node.TotalSize);
        }
        foreach (var child in node.Children)
        {
            AssertAllCompleteNodesMatchSum(child);
        }
    }

    private static long SumTree(SizeNode node) =>
        node.IsDirectory ? node.Children.Sum(SumTree) : node.FileSize;
}
