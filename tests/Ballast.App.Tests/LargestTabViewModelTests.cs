using Ballast.App.ViewModels;
using Ballast.Core.Scanning;

namespace Ballast.App.Tests;

public class LargestTabViewModelTests
{
    /// <summary>Fixed clock for age-filter determinism.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Tree: root{ videos{ a.mp4 500, b.txt 100 }, docs{ c.mp4 400, d.log 50 }, e.mp4 600, empty }.</summary>
    private static LargestTabViewModel CreateVm(Action<SizeNode>? locate = null)
    {
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\root")
            .AddFile(@"C:\root\videos\a.mp4", 500)
            .AddFile(@"C:\root\videos\b.txt", 100)
            .AddFile(@"C:\root\docs\c.mp4", 400)
            .AddFile(@"C:\root\docs\d.log", 50)
            .AddFile(@"C:\root\e.mp4", 600)
            .AddDirectory(@"C:\root\empty");
        var root = TreeFake.Scan(fs, @"C:\root").Root;
        return new LargestTabViewModel(root, locate: locate, asOf: () => Now);
    }

    [Fact]
    public void TopLists_AreOrderedBySizeDesc_WithCountsAndTotals()
    {
        var vm = CreateVm();
        Assert.Equal(["e.mp4", "a.mp4", "c.mp4", "b.txt", "d.log"], vm.Files.Select(f => f.Name));
        Assert.Equal(["videos", "docs", "empty"], vm.Folders.Select(f => f.Name));

        Assert.Equal("5 files, 1.6 KB", vm.FilesTotalText);
        Assert.Equal("3 folders, 1.0 KB", vm.FoldersTotalText);
        Assert.False(vm.HasChips);
    }

    [Fact]
    public void Ranks_AreOneBasedPositions()
    {
        var vm = CreateVm();
        Assert.Equal([1, 2, 3, 4, 5], vm.Files.Select(f => f.Rank));
        Assert.Equal([1, 2, 3], vm.Folders.Select(f => f.Rank));
    }

    [Fact]
    public void Rows_ShowSize_AndModified_AndPath()
    {
        var vm = CreateVm();
        var first = vm.Files[0];
        Assert.Equal("600 B", first.SizeText);
        Assert.Equal(@"C:\root\e.mp4", first.PathText);
        Assert.Equal(
            TreeFake.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            first.ModifiedText);
    }

    [Fact]
    public void ExtensionFilter_NarrowsLists_AndUpdatesTotals()
    {
        var vm = CreateVm();
        vm.ExtensionText = "MP4"; // case-insensitive
        vm.ApplyFiltersCommand.Execute(null);

        Assert.Equal(["e.mp4", "a.mp4", "c.mp4"], vm.Files.Select(f => f.Name));
        Assert.Empty(vm.Folders); // extension never matches folders
        Assert.Equal("3 files, 1.5 KB", vm.FilesTotalText);
        Assert.Equal("0 folders, 0 B", vm.FoldersTotalText);
        Assert.True(vm.HasChips);
        Assert.Equal("ext=mp4", vm.AppliedDescription);
        Assert.Equal("ext=mp4", vm.Chips.Single().Label);
    }

    [Fact]
    public void SizeAndAgeFilters_CombineWithAnd()
    {
        var vm = CreateVm();
        vm.MinSizeText = "450B";
        vm.MinAgeText = "1s";
        vm.ApplyFiltersCommand.Execute(null);

        // Every fake entry is modified at TreeFake.Time < Now-1s; size >= 450 keeps e.mp4/a.mp4(+videos, docs at exactly 450).
        Assert.Equal(["e.mp4", "a.mp4"], vm.Files.Select(f => f.Name));
        Assert.Equal(["videos", "docs"], vm.Folders.Select(f => f.Name));
        Assert.Equal(2, vm.Chips.Count);
    }

    [Fact]
    public void SizeFilter_AppliesToFoldersByTotalSize()
    {
        var vm = CreateVm();
        vm.MinSizeText = "500B";
        vm.ApplyFiltersCommand.Execute(null);
        Assert.Equal(["videos"], vm.Folders.Select(f => f.Name));
        Assert.Equal("1 folders, 600 B", vm.FoldersTotalText);
    }

    [Fact]
    public void InvalidFilter_KeepsPreviousApplied_AndShowsError()
    {
        var vm = CreateVm();
        vm.MinSizeText = "100MB";
        vm.ApplyFiltersCommand.Execute(null);
        var totalsBefore = vm.FilesTotalText;

        vm.MinSizeText = "not-a-size";
        vm.ApplyFiltersCommand.Execute(null);

        Assert.True(vm.HasError);
        Assert.False(string.IsNullOrEmpty(vm.ErrorText));
        Assert.Equal(totalsBefore, vm.FilesTotalText); // filter unchanged
    }

    [Fact]
    public void RemoveChip_ClearsThatCriterion_AndReapplies()
    {
        var vm = CreateVm();
        vm.ExtensionText = "mp4";
        vm.MinSizeText = "100B";
        vm.ApplyFiltersCommand.Execute(null);
        Assert.Equal(2, vm.Chips.Count);

        vm.Chips[1].RemoveCommand.Execute(null); // remove the size chip

        Assert.Equal("mp4", vm.ExtensionText);
        Assert.Equal("", vm.MinSizeText);
        Assert.Equal(["e.mp4", "a.mp4", "c.mp4"], vm.Files.Select(f => f.Name));
        Assert.Single(vm.Chips);
        Assert.Equal("ext=mp4", vm.AppliedDescription);
    }

    [Fact]
    public void EmptyFilterFields_ClearAllChips()
    {
        var vm = CreateVm();
        vm.ExtensionText = "mp4";
        vm.ApplyFiltersCommand.Execute(null);
        Assert.True(vm.HasChips);

        vm.ExtensionText = "";
        vm.ApplyFiltersCommand.Execute(null);

        Assert.False(vm.HasChips);
        Assert.Equal(5, vm.Files.Count);
        Assert.Equal(0, vm.AppliedDescription.Length);
    }

    [Fact]
    public void Locate_DelegatesToCallback()
    {
        var located = new List<SizeNode>();
        var vm = CreateVm(locate: located.Add);

        vm.Locate(vm.Files[0]);

        Assert.Single(located);
        Assert.Equal("e.mp4", located[0].Name);
    }
}
