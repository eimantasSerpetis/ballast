using Ballast.Core.Scanning;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>Lazy tree children: sorting (size desc, ordinal name tie-break), path lookup, reparse flags.</summary>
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
        var tree = new TreeService(() => ScanTree());
        var level = tree.GetChildren("")!;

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
        var tree = new TreeService(() => ScanTree());

        var root = tree.GetChildren("")!;
        Assert.Equal("C:\\data", root.Path);

        var a = tree.GetChildren("c:\\DATA\\a")!;
        Assert.Equal("C:\\data\\A", a.Path);
        Assert.Equal(50, a.TotalSize);
        Assert.Equal("inner.txt", a.Children.Single().Name);
    }

    [Fact]
    public void UnknownPath_AndMissingResult_ReturnNull()
    {
        var none = new TreeService(() => null);
        Assert.Null(none.GetChildren(""));

        var tree = new TreeService(() => ScanTree());
        Assert.Null(tree.GetChildren("C:\\data\\nope"));
        Assert.Null(tree.GetChildren("C:\\data\\a1.txt")); // a file, not a folder
    }

    [Fact]
    public void ReparsePoint_IsFlagged_ZeroSize()
    {
        var tree = new TreeService(() => ScanTree());
        var level = tree.GetChildren("C:\\data")!;
        var junction = level.Children.Single(c => c.Name == "junction");
        Assert.True(junction.IsReparsePoint);
        Assert.Equal(0, junction.TotalSize);
    }
}
