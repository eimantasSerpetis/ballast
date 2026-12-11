using Ballast.Core.Scanning;
using Ballast.Core.Visualization;

namespace Ballast.Core.Tests;

public class TreemapBuilderTests
{
    [Fact]
    public void EmptyFolder_AndZeroViewport_YieldNoTiles()
    {
        Assert.Empty(TreemapBuilder.Build(Folder("root"), 400, 300));
        var empty = Folder("root");
        Assert.Empty(TreemapBuilder.Build(empty, 400, 300));
    }

    [Fact]
    public void ChildrenAreas_AreProportionalToSizes()
    {
        var root = Folder("root", File("big.mkv", 3000), File("mid.mp3", 1000));
        var tiles = TreemapBuilder.Build(root, 400, 100);

        Assert.Equal(2, tiles.Count);
        var big = tiles.Single(t => t.Node.Name == "big.mkv");
        var mid = tiles.Single(t => t.Node.Name == "mid.mp3");
        Assert.Equal(3.0, big.Rect.Width * big.Rect.Height / (mid.Rect.Width * mid.Rect.Height), 1e-6);
    }

    [Fact]
    public void SmallTiles_CollapseIntoSingleOtherTile()
    {
        var children = new List<SizeNode> { File("huge.iso", 1_000_000) };
        for (var i = 0; i < 20; i++)
        {
            children.Add(File($"tiny{i}.log", 10));
        }

        var root = Folder("root", [.. children]);
        var tiles = TreemapBuilder.Build(root, 300, 200);

        var other = tiles.Where(t => t.IsOtherTile).ToList();
        Assert.Single(other);
        Assert.Equal(20, other[0].ChildCount);
        Assert.Equal(200, other[0].Bytes);
        Assert.Contains(tiles, t => t.Node.Name == "huge.iso");
        Assert.DoesNotContain(tiles, t => t.Node.Name.StartsWith("tiny", StringComparison.Ordinal));
    }

    [Fact]
    public void Folders_RecurseWhenLargeEnough_AndChildrenStayInside()
    {
        var root = Folder("root",
            Folder("sub", File("a.txt", 600), File("b.bin", 400)),
            File("loose.dat", 1000));
        var tiles = TreemapBuilder.Build(root, 400, 400);

        var sub = tiles.Single(t => t.Node.Name == "sub");
        Assert.True(sub.IsFolder);
        var a = tiles.Single(t => t.Node.Name == "a.txt");
        var b = tiles.Single(t => t.Node.Name == "b.bin");

        // Grandchildren are laid out inside the folder tile's inner area.
        Assert.True(a.Rect.X >= sub.Rect.X && a.Rect.Right <= sub.Rect.Right);
        Assert.True(a.Rect.Y >= sub.Rect.Y && a.Rect.Bottom <= sub.Rect.Bottom);
        Assert.Equal(0.6, a.Rect.Width * a.Rect.Height / ((b.Rect.Width * b.Rect.Height) + (a.Rect.Width * a.Rect.Height)), 1e-6);

        // Painter's order: the folder tile is emitted before its children.
        var subIndex = -1;
        var aIndex = -1;
        for (var i = 0; i < tiles.Count; i++)
        {
            if (ReferenceEquals(tiles[i], sub))
            {
                subIndex = i;
            }

            if (ReferenceEquals(tiles[i], a))
            {
                aIndex = i;
            }
        }

        Assert.True(subIndex >= 0 && aIndex > subIndex);
    }

    [Fact]
    public void ZeroSizeChildren_AreExcluded()
    {
        var root = Folder("root",
            File("real.bin", 1000),
            File("zero.tmp", 0));
        var emptyFolder = Folder("nothing");
        root.ChildrenList.Add(emptyFolder);

        var tiles = TreemapBuilder.Build(root, 400, 300);
        Assert.DoesNotContain(tiles, t => t.Node.Name == "zero.tmp");
        Assert.DoesNotContain(tiles, t => t.Node.Name == "nothing");
        Assert.Contains(tiles, t => t.Node.Name == "real.bin");
    }

    [Fact]
    public void MixedTree_TilesStayInsideViewport_WithoutOverlap()
    {
        var root = Folder("root",
            Folder("docs", File("r.pdf", 700), File("n.docx", 300)),
            Folder("media", File("v.mkv", 5000), File("s.mp3", 200)),
            File("big.zip", 2000),
            File("app.exe", 800),
            File("readme", 1));
        var tiles = TreemapBuilder.Build(root, 500, 350);

        Assert.NotEmpty(tiles);
        foreach (var tile in tiles)
        {
            Assert.False(tile.Rect.IsEmpty);
            Assert.True(tile.Rect.X >= -1e-6 && tile.Rect.Y >= -1e-6);
            Assert.True(tile.Rect.Right <= 500 + 1e-6 && tile.Rect.Bottom <= 350 + 1e-6);
        }

        for (var i = 0; i < tiles.Count; i++)
        {
            for (var j = i + 1; j < tiles.Count; j++)
            {
                // Full containment is legitimate nesting (folder tile → its children);
                // any partial overlap between unrelated tiles is a layout bug.
                var overlap = OverlapArea(tiles[i].Rect, tiles[j].Rect);
                if (overlap > 1e-6)
                {
                    var containsA = Contains(tiles[j].Rect, tiles[i].Rect);
                    var containsB = Contains(tiles[i].Rect, tiles[j].Rect);
                    Assert.True(containsA || containsB,
                        $"tiles {tiles[i].Node.Name} and {tiles[j].Node.Name} partially overlap");
                }
            }
        }
    }

    private static bool Contains(TreemapRect outer, TreemapRect inner) =>
        inner.X >= outer.X - 1e-6 && inner.Y >= outer.Y - 1e-6 &&
        inner.Right <= outer.Right + 1e-6 && inner.Bottom <= outer.Bottom + 1e-6;

    [Fact]
    public void FileTiles_GetCategory_FromExtension()
    {
        var root = Folder("root", File("movie.mp4", 100), File("notes.txt", 100), File("setup.exe", 100));
        var tiles = TreemapBuilder.Build(root, 300, 300);

        Assert.Equal(ExtensionCategory.Media, tiles.Single(t => t.Node.Name == "movie.mp4").Category);
        Assert.Equal(ExtensionCategory.Documents, tiles.Single(t => t.Node.Name == "notes.txt").Category);
        Assert.Equal(ExtensionCategory.Executables, tiles.Single(t => t.Node.Name == "setup.exe").Category);
    }

    private static double OverlapArea(TreemapRect a, TreemapRect b)
    {
        var w = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X);
        var h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
        return (w <= 0 || h <= 0) ? 0 : w * h;
    }

    private static SizeNode File(string name, long size) => new()
    {
        Name = name,
        FullPath = "\\" + name,
        IsDirectory = false,
        FileSize = size,
        TotalSize = size,
        IsComplete = true,
    };

    private static SizeNode Folder(string name, params SizeNode[] children)
    {
        var folder = new SizeNode
        {
            Name = name,
            FullPath = "\\" + name,
            IsDirectory = true,
            TotalSize = children.Sum(c => c.TotalSize),
            IsComplete = true,
        };
        foreach (var child in children)
        {
            child.Parent = folder;
            folder.ChildrenList.Add(child);
        }

        return folder;
    }
}
