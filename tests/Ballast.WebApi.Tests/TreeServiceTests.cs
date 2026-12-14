using Ballast.Core.Scanning;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>Lazy tree children: sorting (size desc, ordinal name tie-break), path lookup, reparse flags — now scoped to a session's tree.</summary>
public sealed class TreeServiceTests
{
    private static ScanResult ScanTree()
    {
        var fs = new FakeFs();
        fs.AddDirectory("C:\\data");
        // Root children: z.txt 400, B 300, A 50, a1.txt 100, ties 10+10, junction 0.
        fs.AddFile("C:\\data\\a1.txt", 100);
        fs.AddDirectory("C:\\data\\A");
        fs.AddFile("C:\\data\\A\\inner.txt", 50);
        fs.AddDirectory("C:\\data\\B");
        fs.AddFile("C:\\data\\B\\big.bin", 300);
        fs.AddFile("C:\\data\\z.txt", 400);
        // tie: two same-size folders, ordinal name order
        fs.AddDirectory("C:\\data\\tie_b");
        fs.AddFile("C:\\data\\tie_b\\f.bin", 10);
        fs.AddDirectory("C:\\data\\tie_a");
        fs.AddFile("C:\\data\\tie_a\\f.bin", 10);
        fs.AddReparseDirectory("C:\\data\\junction");

        var result = Scanner.Scan(fs, "C:\\data");
        Assert.True(result.Completed);
        return result;
    }

    [Fact]
    public void Children_AreSizeSorted_WithOrdinalTieBreak()
    {
        var tree = new TreeService([]);
        var level = tree.GetChildren(ScanTree(), "")!;

        Assert.Equal("C:\\data", level.Path);
        var names = level.Children.Select(c => c.Name).ToList();
        // 400, 300, 100, 50, 10, 10(tie: tie_a before tie_b), 0 junction
        Assert.Equal(
            ["z.txt", "B", "a1.txt", "A", "tie_a", "tie_b", "junction"],
            names);
    }

    [Fact]
    public void PathLookup_IsCaseInsensitive_AndRootsOnEmptyPath()
    {
        var tree = new TreeService([]);
        var result = ScanTree();

        var root = tree.GetChildren(result, "")!;
        Assert.Equal("C:\\data", root.Path);

        var a = tree.GetChildren(result, "c:\\DATA\\a")!;
        Assert.Equal("C:\\data\\A", a.Path);
        Assert.Equal(50, a.TotalSize);
        Assert.Equal("inner.txt", a.Children.Single().Name);
    }

    [Fact]
    public void UnknownPath_AndMissingResult_ReturnNull()
    {
        var tree = new TreeService([]);
        Assert.Null(tree.GetChildren(null, ""));

        var result = ScanTree();
        Assert.Null(tree.GetChildren(result, "C:\\data\\nope"));
        Assert.Null(tree.GetChildren(result, "C:\\data\\a1.txt")); // a file, not a folder
    }

    [Fact]
    public void ReparsePoint_IsFlagged_ZeroSize()
    {
        var tree = new TreeService([]);
        var result = ScanTree();
        var level = tree.GetChildren(result, "C:\\data")!;
        var junction = level.Children.Single(c => c.Name == "junction");
        Assert.True(junction.IsReparsePoint);
        Assert.Equal(0, junction.TotalSize);
    }

    [Fact]
    public void Children_ResolvePerSession()
    {
        // Two completed sessions must serve their own trees independently.
        var host = new ScanHost((path, _, _) =>
        {
            var fs = new FakeFs();
            fs.AddDirectory(path);
            fs.AddFile($"{path}\\marker-{path[^1]}.txt", 10);
            return Scanner.Scan(fs, path);
        });

        var a = host.TryStart("C:\\a");
        Assert.NotNull(a);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (host.Get(a.Id)!.Status == ScanStatus.Running && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }

        var b = host.TryStart("C:\\b");
        Assert.NotNull(b);
        while (host.Get(b.Id)!.Status == ScanStatus.Running && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }

        var tree = new TreeService([]);
        var levelA = tree.GetChildren(host.Get(a.Id)!.Result, "")!;
        var levelB = tree.GetChildren(host.Get(b.Id)!.Result, "")!;
        Assert.Equal("C:\\a", levelA.Path);
        Assert.Equal("marker-a.txt", levelA.Children.Single().Name);
        Assert.Equal("marker-b.txt", levelB.Children.Single().Name);
    }
}
