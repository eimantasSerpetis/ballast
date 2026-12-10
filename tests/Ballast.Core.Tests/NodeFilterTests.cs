using Ballast.Core.Filters;
using Ballast.Core.Scanning;

namespace Ballast.Core.Tests;

public class NodeFilterTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static SizeNode File(string name, long size, DateTimeOffset? modified = null)
    {
        var modifiedUtc = modified ?? AsOf;
        return new SizeNode
        {
            Name = name,
            FullPath = name,
            IsDirectory = false,
            FileSize = size,
            TotalSize = size,
            IsComplete = true,
            ModifiedUtc = modifiedUtc,
        };
    }

    private static SizeNode Folder(string name, long totalSize)
    {
        return new SizeNode
        {
            Name = name,
            FullPath = name,
            IsDirectory = true,
            TotalSize = totalSize,
            IsComplete = true,
            ModifiedUtc = AsOf,
        };
    }

    [Fact]
    public void EmptyFilter_MatchesEverything()
    {
        Assert.True(NodeFilter.None.Matches(File("a.txt", 1), AsOf));
        Assert.True(NodeFilter.None.Matches(Folder("dir", 0), AsOf));
    }

    [Fact]
    public void Extension_IsCaseInsensitive_AndAppliesToFilesOnly()
    {
        var filter = new NodeFilter(Extension: "mp4");
        Assert.True(filter.Matches(File("Movie.MP4", 10), AsOf));
        Assert.True(filter.Matches(File("movie.mp4", 10), AsOf));
        Assert.False(filter.Matches(File("movie.mp41", 10), AsOf)); // suffix must not match
        Assert.False(filter.Matches(File("movie", 10), AsOf));
        Assert.False(filter.Matches(Folder("movie.mp4", 500), AsOf)); // directories never match ext
    }

    [Fact]
    public void Extension_WithLeadingDot_Matches()
    {
        var filter = new NodeFilter(Extension: ".MP4");
        Assert.True(filter.Matches(File("movie.mp4", 10), AsOf));
    }

    [Fact]
    public void MinSize_IsInclusive()
    {
        var filter = new NodeFilter(MinSize: 100);
        Assert.True(filter.Matches(File("f", 100), AsOf));
        Assert.False(filter.Matches(File("f", 99), AsOf));
        Assert.True(filter.Matches(Folder("d", 100), AsOf)); // folders compare by total size
    }

    [Fact]
    public void MinAge_IsInclusive_AndRejectsUnknownTime()
    {
        var filter = new NodeFilter(MinAge: TimeSpan.FromDays(30));
        Assert.True(filter.Matches(File("old", 1, modified: AsOf - TimeSpan.FromDays(30)), AsOf));
        Assert.False(filter.Matches(
            File("new", 1, modified: AsOf - TimeSpan.FromDays(30) + TimeSpan.FromSeconds(1)), AsOf));
        Assert.False(filter.Matches(File("unknown", 1, modified: DateTimeOffset.MinValue), AsOf));
    }

    [Fact]
    public void Criteria_CombineWithAnd()
    {
        var filter = new NodeFilter(Extension: "log", MinSize: 50, MinAge: TimeSpan.FromDays(1));
        Assert.True(filter.Matches(File("a.log", 50, modified: AsOf - TimeSpan.FromDays(1)), AsOf));
        Assert.False(filter.Matches(File("a.log", 49, modified: AsOf - TimeSpan.FromDays(1)), AsOf));
        Assert.False(filter.Matches(File("a.txt", 50, modified: AsOf - TimeSpan.FromDays(1)), AsOf));
        Assert.False(filter.Matches(File("a.log", 50, modified: AsOf), AsOf));
    }
}

public class LargestQueryTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Tree: root{ videos{ a.mp4 500, b.txt 100 }, docs{ c.mp4 400, d.log 50 }, e.mp4 600, empty }.</summary>
    private static SizeNode Tree()
    {
        var a = Leaf(500, "a.mp4");
        var b = Leaf(100, "b.txt");
        var c = Leaf(400, "c.mp4");
        var d = Leaf(50, "d.log");
        var e = Leaf(600, "e.mp4");
        var videos = Branch(600, "videos", a, b);
        var docs = Branch(450, "docs", c, d);
        var empty = Branch(0, "empty");
        return Branch(1150, "root", videos, docs, e, empty);
    }

    private static SizeNode Branch(long totalSize, string name, params SizeNode[] children)
    {
        var node = new SizeNode
        {
            Name = name,
            FullPath = "\\" + name,
            IsDirectory = true,
            TotalSize = totalSize,
            IsComplete = true,
            ModifiedUtc = AsOf,
        };
        foreach (var child in children)
        {
            child.Parent = node;
            node.ChildrenList.Add(child);
        }

        return node;
    }

    private static SizeNode Leaf(long size, string name)
    {
        return new SizeNode
        {
            Name = name,
            FullPath = "\\" + name,
            IsDirectory = false,
            FileSize = size,
            TotalSize = size,
            IsComplete = true,
            ModifiedUtc = AsOf,
        };
    }

    [Fact]
    public void TopFiles_AreOrderedBySizeDesc()
    {
        var files = LargestQuery.TopFiles(Tree(), 10, NodeFilter.None, AsOf);
        Assert.Equal(["e.mp4", "a.mp4", "c.mp4", "b.txt", "d.log"], files.Select(f => f.Name));
    }

    [Fact]
    public void TopFiles_RespectCount()
    {
        var files = LargestQuery.TopFiles(Tree(), 2, NodeFilter.None, AsOf);
        Assert.Equal(["e.mp4", "a.mp4"], files.Select(f => f.Name));
    }

    [Fact]
    public void TopFolders_ExcludeRoot_AndReparsePoints()
    {
        var root = Tree();
        root.ChildrenList.Add(new SizeNode
        {
            Name = "junction",
            FullPath = "\\junction",
            IsDirectory = true,
            IsReparsePoint = true,
            TotalSize = 9999,
            IsComplete = true,
            ModifiedUtc = AsOf,
        });
        var folders = LargestQuery.TopFolders(root, 10, NodeFilter.None, AsOf);
        Assert.Equal(["videos", "docs", "empty"], folders.Select(f => f.Name));
    }

    [Fact]
    public void ExtensionFilter_NarrowsTopLists()
    {
        var filter = new NodeFilter(Extension: "mp4");
        Assert.Equal(
            ["e.mp4", "a.mp4", "c.mp4"],
            LargestQuery.TopFiles(Tree(), 100, filter, AsOf).Select(f => f.Name));
        // Extension filter never matches folders: empty folder result.
        Assert.Empty(LargestQuery.TopFolders(Tree(), 100, filter, AsOf));
    }

    [Fact]
    public void SizeFilter_NarrowsTopLists_AndMatchesFoldersByTotalSize()
    {
        var sizeFilter = new NodeFilter(MinSize: 500);
        Assert.Equal(
            ["e.mp4", "a.mp4"],
            LargestQuery.TopFiles(Tree(), 100, sizeFilter, AsOf).Select(f => f.Name));
        Assert.Equal(
            ["videos"],
            LargestQuery.TopFolders(Tree(), 100, sizeFilter, AsOf).Select(f => f.Name));
    }

    [Fact]
    public void EmptyResults_WhenNothingMatches()
    {
        var filter = new NodeFilter(Extension: "xyz");
        Assert.Empty(LargestQuery.TopFiles(Tree(), 10, filter, AsOf));
        var totals = LargestQuery.FileTotals(Tree(), filter, AsOf);
        Assert.Equal(0, totals.Count);
        Assert.Equal(0, totals.Bytes);
    }

    [Fact]
    public void Totals_CountAllMatches()
    {
        var filter = new NodeFilter(Extension: "mp4");
        var totals = LargestQuery.FileTotals(Tree(), filter, AsOf);
        Assert.Equal(3, totals.Count);
        Assert.Equal(600 + 500 + 400, totals.Bytes);

        var folderTotals = LargestQuery.FolderTotals(Tree(), NodeFilter.None, AsOf);
        Assert.Equal(3, folderTotals.Count); // videos, docs, empty (root excluded)
        Assert.Equal(600 + 450, folderTotals.Bytes);
    }

    [Fact]
    public void CombinedFilter_RequiresAllCriteria()
    {
        var filter = new NodeFilter(Extension: "mp4", MinSize: 550);
        Assert.Equal(["e.mp4"], LargestQuery.TopFiles(Tree(), 10, filter, AsOf).Select(f => f.Name));
    }
}
