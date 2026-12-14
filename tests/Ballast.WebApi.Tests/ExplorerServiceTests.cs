using Ballast.Core.FileSystem;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Explorer listing (decision 58): arbitrary-path rows + non-recursive quick stats,
/// access-denied stub rows (locked child folders and a locked target), reparse flags,
/// 404 for unknown paths, and abort on client disconnect.
/// </summary>
public sealed class ExplorerServiceTests
{
    private static FakeFs Fs()
    {
        var fs = new FakeFs();
        fs.AddDirectory("C:\\data");
        fs.AddFile("C:\\data\\small.txt", 100);
        fs.AddFile("C:\\data\\big.bin", 50);
        fs.AddDirectory("C:\\data\\sub");
        fs.AddFile("C:\\data\\sub\\inner.txt", 999); // must NOT count into the parent's stats
        fs.AddDirectory("C:\\data\\empty");
        fs.AddReparseDirectory("C:\\data\\junction");
        return fs;
    }

    [Fact]
    public void List_ReturnsRows_AndDirectChildQuickStats()
    {
        var service = new ExplorerService(Fs());
        var listing = service.List("C:\\data", CancellationToken.None)!;

        Assert.Equal("C:\\data", listing.Path);
        Assert.Equal("data", listing.Name);
        Assert.False(listing.AccessDenied);
        Assert.Equal(2, listing.Stats.FileCount);
        Assert.Equal(3, listing.Stats.FolderCount); // sub, empty, junction
        Assert.Equal(150, listing.Stats.TotalSize); // direct files only, never recursive

        var sub = listing.Rows.Single(r => r.Name == "sub");
        Assert.True(sub.IsDir);
        Assert.Equal(0, sub.Size); // folder sizes are unknown without recursion
        Assert.Equal("C:\\data\\sub", sub.Path);
        Assert.False(sub.AccessDenied);

        Assert.Equal("C:\\data\\big.bin", listing.Rows.Single(r => r.Name == "big.bin").Path);
        Assert.Equal(50, listing.Rows.Single(r => r.Name == "big.bin").Size);

        var junction = listing.Rows.Single(r => r.Name == "junction");
        Assert.True(junction.IsReparsePoint);
        Assert.False(junction.AccessDenied);
    }

    [Fact]
    public void LockedChildDirectory_BecomesAccessDeniedStubRow()
    {
        var fs = Fs();
        fs.AddAccessDeniedDirectory("C:\\data\\locked");
        var service = new ExplorerService(fs);

        var listing = service.List("c:\\DATA", CancellationToken.None)!; // case-insensitive
        Assert.Equal(4, listing.Stats.FolderCount);

        var locked = listing.Rows.Single(r => r.Name == "locked");
        Assert.True(locked.AccessDenied);
        Assert.True(locked.IsDir);
        Assert.Equal(0, locked.Size); // no details
        Assert.Equal(default, locked.ModifiedUtc);

        var sub = listing.Rows.Single(r => r.Name == "sub");
        Assert.False(sub.AccessDenied);
    }

    [Fact]
    public void LockedTarget_ReturnsAccessDeniedFlag_WithEmptyRows_NeverThrows()
    {
        var fs = Fs();
        fs.AddAccessDeniedDirectory("C:\\data\\locked");
        var service = new ExplorerService(fs);

        var listing = service.List("C:\\data\\locked", CancellationToken.None)!;
        Assert.True(listing.AccessDenied);
        Assert.Empty(listing.Rows);
        Assert.Equal(0, listing.Stats.FileCount);
        Assert.Equal(0, listing.Stats.TotalSize);
    }

    [Fact]
    public void UnknownPath_AndFilePath_ReturnNull()
    {
        var fs = Fs();
        var service = new ExplorerService(fs);

        Assert.Null(service.List("C:\\data\\nope", CancellationToken.None));
        Assert.Null(service.List("C:\\data\\small.txt", CancellationToken.None)); // a file
        Assert.Null(service.List("", CancellationToken.None));
        Assert.Null(service.List("  ", CancellationToken.None));
    }

    [Fact]
    public void Normalize_TrimsTrailingSeparators_ButKeepsDriveRoot()
    {
        Assert.Equal("C:\\data", ExplorerService.Normalize("C:\\data\\"));
        Assert.Equal("C:\\data", ExplorerService.Normalize("  C:\\data/ "));
        Assert.Equal("C:\\", ExplorerService.Normalize("C:\\"));
        Assert.Equal("c:/", ExplorerService.Normalize("c:/")); // drive roots pass through untouched
    }

    [Fact]
    public void ClientDisconnect_AbortsEnumeration()
    {
        var service = new ExplorerService(Fs());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => service.List("C:\\data", cts.Token));
    }
}
