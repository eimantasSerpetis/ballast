using System.Diagnostics;
using Ballast.Core.Scanning;
using Ballast.Core.Visualization;

namespace Ballast.Core.Tests;

/// <summary>Performance guard for the treemap build (slice 09): a 200k+ entry scan must lay out fast enough to stay interactive.</summary>
public class TreemapPerfTests
{
    /// <summary>Synthetic tree: root + 50k directories × (1 subdirectory + 3 files) ≈ 250k nodes.</summary>
    private static SizeNode BuildDeepTree(int directoryCount)
    {
        var root = new SizeNode { Name = "root", FullPath = @"C:\root", IsDirectory = true };
        for (var i = 0; i < directoryCount; i++)
        {
            var dir = new SizeNode
            {
                Name = $"dir{i:D6}",
                FullPath = $@"C:\root\dir{i:D6}",
                IsDirectory = true,
                Parent = root,
            };
            var sub = new SizeNode
            {
                Name = "sub",
                FullPath = $@"C:\root\dir{i:D6}\sub",
                IsDirectory = true,
                Parent = dir,
            };
            for (var f = 0; f < 3; f++)
            {
                var file = new SizeNode
                {
                    Name = $"file{f}.ext{(f % 6)}",
                    FullPath = $@"C:\root\dir{i:D6}\sub\file{f}.ext{f}",
                    Parent = sub,
                    TotalSize = 1000 + f,
                };
                sub.ChildrenList.Add(file);
                sub.TotalSize += file.TotalSize;
            }

            dir.TotalSize = sub.TotalSize;
            dir.ChildrenList.Add(sub);
            root.ChildrenList.Add(dir);
            root.TotalSize += dir.TotalSize;
        }

        root.IsComplete = true;
        return root;
    }

    [Fact]
    public void Build_DeepTree_200kNodes_CompletesWellWithinInteractiveBudget()
    {
        var root = BuildDeepTree(directoryCount: 50_000);
        var totalNodes = 1 + (50_000 * 5);
        Assert.True(totalNodes >= 200_000);

        var stopwatch = Stopwatch.StartNew();
        var tiles = TreemapBuilder.Build(root, 1200, 800);
        stopwatch.Stop();

        Assert.NotEmpty(tiles);
        // Interactive budget per slice 09 acceptance: layout must feel instant. Generous bound
        // so CI runners never flake; observed runtime is orders of magnitude below this.
        Assert.True(
            stopwatch.ElapsedMilliseconds < 3000,
            $"TreemapBuilder.Build over {totalNodes} nodes took {stopwatch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Build_PathologicalFlatFolder_200kDirectChildren_CompletesWellWithinInteractiveBudget()
    {
        var root = new SizeNode { Name = "root", FullPath = @"C:\root", IsDirectory = true };
        for (var i = 0; i < 200_000; i++)
        {
            var file = new SizeNode
            {
                Name = $"file{i:D6}.dat",
                FullPath = $@"C:\root\file{i:D6}.dat",
                Parent = root,
                TotalSize = 1 + (i % 1000),
            };
            root.ChildrenList.Add(file);
            root.TotalSize += file.TotalSize;
        }

        root.IsComplete = true;

        var stopwatch = Stopwatch.StartNew();
        var tiles = TreemapBuilder.Build(root, 1200, 800);
        stopwatch.Stop();

        Assert.NotEmpty(tiles);
        Assert.True(
            stopwatch.ElapsedMilliseconds < 3000,
            $"Flat 200k-children layout took {stopwatch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Build_TinyViewport_BoundsTileCount()
    {
        var root = BuildDeepTree(directoryCount: 10_000);
        // Collapse rule must keep the tile count proportional to viewport area, not tree size.
        var tiles = TreemapBuilder.Build(root, 400, 300);
        Assert.True(tiles.Count <= 20_000, $"Tile count {tiles.Count} exceeds viewport-area bound");
    }
}
