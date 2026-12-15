using Ballast.Core.Scanning;

namespace Ballast.WebApi.Tests;

/// <summary>Slice-26 tree persistence (decision 63): gzip round trip, size cap, retention
/// eviction, and the lazy history-backed session hydration.</summary>
public sealed class ScanTreeStoreTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"ballast-trees-{Guid.NewGuid():N}");

    private ScanTreeStore NewStore() => new(_directory);

    private static ScanResult SmallResult()
    {
        var fs = new FakeFs();
        fs.AddDirectory(@"C:\root");
        fs.AddFile(@"C:\root\file.txt", 1234);
        var result = Scanner.Scan(fs, @"C:\root");
        Assert.True(result.Completed);
        return result;
    }

    [Fact]
    public void Save_Load_RoundTrip_KeepsTreeAndSizes()
    {
        var store = NewStore();
        var treeFile = store.Save("scan-1", SmallResult());

        Assert.NotNull(treeFile);
        Assert.True(store.Exists(treeFile));

        var loaded = store.Load(treeFile);
        Assert.NotNull(loaded);
        Assert.Equal(@"C:\root", loaded.Root.FullPath);
        Assert.Equal(1234, loaded.Root.TotalSize);
        Assert.Equal(1, loaded.Statistics.Files);
        var child = Assert.Single(loaded.Root.Children);
        Assert.Equal("file.txt", child.Name);
        Assert.Equal(1234, child.TotalSize);
        Assert.Equal(loaded.Root, child.Parent);
    }

    [Fact]
    public void Save_OverSizeCap_IsNotPersisted_AndLeavesNoTempFile()
    {
        var store = new ScanTreeStore(_directory, maxTreeBytes: 1);
        Assert.Null(store.Save("scan-big", SmallResult()));
        Assert.Empty(Directory.EnumerateFiles(_directory));
    }

    [Fact]
    public void Retain_KeepsNewest5_DeletesOlderTrees()
    {
        var store = NewStore();
        var entries = new List<HistoryEntry>();
        for (var i = 0; i < ScanTreeStore.MaxTrees + 2; i++)
        {
            var treeFile = store.Save($"scan-{i:00}", SmallResult());
            Assert.NotNull(treeFile);
            entries.Add(new HistoryEntry(
                $@"C:\scan{i:00}", DateTimeOffset.UtcNow, 1, "completed", 1, 1, 1, $"scan-{i:00}", treeFile));
        }

        store.Retain(entries);

        // Newest first: the first MaxTrees entries keep their files, older ones are evicted.
        for (var i = 0; i < entries.Count; i++)
        {
            Assert.Equal(i >= ScanTreeStore.MaxTrees, !store.Exists(entries[i].TreeFile));
        }
    }

    [Fact]
    public void Retain_SkipsEntriesWithoutTrees()
    {
        var store = NewStore();
        var entries = new List<HistoryEntry>();
        for (var i = 0; i < ScanTreeStore.MaxTrees; i++)
        {
            entries.Add(new HistoryEntry(
                $@"C:\scan{i:00}", DateTimeOffset.UtcNow, 1, "completed", 1, 1, 1, $"scan-{i:00}", null));
        }

        store.Retain(entries);
        Assert.Empty(Directory.EnumerateFiles(_directory, "*.json.gz"));
    }

    [Fact]
    public void Load_MissingOrCorruptFile_ReturnsNull()
    {
        var store = NewStore();
        Assert.Null(store.Load("absent.json.gz"));
        Assert.Null(store.Load(null));

        File.WriteAllText(store.PathOf("corrupt.json.gz"), "not gzip");
        Assert.Null(store.Load("corrupt.json.gz"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // best-effort cleanup of a self-created temp dir
        }
    }
}
