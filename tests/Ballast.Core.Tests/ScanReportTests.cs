using Ballast.Core.Reporting;
using Ballast.Core.Scanning;

namespace Ballast.Core.Tests;

public class ScanReportTests
{
    private static ScanResult ScanFakeTree()
    {
        var fs = new FakeFileSystem();
        fs.AddFile("C:/root/a.txt", 100);
        fs.AddFile("C:/root/sub/b.bin", 50);
        fs.AddFile("C:/root/sub/inner/c.bin", 25);
        fs.AddReparseDirectory("C:/root/jlink");
        fs.AddFile("C:/root/jlink/hidden.bin", 999); // must not be counted: reparse point not followed
        fs.Deny("C:/root/locked");

        return Scanner.Scan(fs, "C:\\root");
    }

    [Fact]
    public void SaveAndLoad_RoundTripsIdenticalTotals()
    {
        var result = ScanFakeTree();
        var report = ScanReport.FromResult(result, "C:\\root", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

        using var stream = new MemoryStream();
        report.Save(stream);
        stream.Position = 0;
        var loaded = ScanReport.Load(stream);

        Assert.Equal(ScanReport.CurrentSchemaVersion, loaded.SchemaVersion);
        Assert.Equal("C:\\root", loaded.RootPath);
        Assert.False(loaded.Cancelled);
        Assert.Equal(result.Statistics, loaded.Statistics);
        Assert.Equal(report.Nodes.Count, loaded.Nodes.Count);

        var tree = loaded.ToTree();
        Assert.Equal(result.Root.TotalSize, tree.TotalSize);
        Assert.Equal(result.Root.FileSize, tree.FileSize);
        Assert.Equal(result.Root.Children.Count, tree.Children.Count);

        var sub = Assert.Single(tree.Children, c => c.Name == "sub");
        Assert.Equal(75, sub.TotalSize);
        var inner = Assert.Single(sub.Children, c => c.Name == "inner");
        Assert.Equal(25, inner.TotalSize);
        Assert.Same(sub, inner.Parent);

        var link = Assert.Single(tree.Children, c => c.Name == "jlink");
        Assert.True(link.IsReparsePoint);
        Assert.Equal(0, link.TotalSize);

        var locked = Assert.Single(tree.Children, c => c.Name == "locked");
        Assert.True(locked.HasErrors);

        var originalFlat = report.Nodes.Select(n => (n.Name, n.TotalSize, n.ParentIndex));
        var reloadedFlat = loaded.Nodes.Select(n => (n.Name, n.TotalSize, n.ParentIndex));
        Assert.Equal(originalFlat, reloadedFlat);
    }

    [Fact]
    public void ToTree_NestedNodes_ParentLinksAndChildOrderPreserved()
    {
        var result = ScanFakeTree();
        var report = ScanReport.FromResult(result, "C:\\root", DateTimeOffset.UtcNow);
        var tree = report.ToTree();

        Assert.Null(tree.Parent);
        var sub = Assert.Single(tree.Children, c => c.Name == "sub");
        Assert.Same(tree, sub.Parent);
        var inner = Assert.Single(sub.Children, c => c.Name == "inner");
        Assert.Same(sub, inner.Parent);
        var innerFile = Assert.Single(inner.Children, c => c.Name == "c.bin");
        Assert.False(innerFile.IsDirectory);
        Assert.Equal(25, innerFile.TotalSize);
    }
}
