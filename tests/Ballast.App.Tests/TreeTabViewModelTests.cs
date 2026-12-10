using Ballast.App.ViewModels;
using Ballast.Core.Scanning;

namespace Ballast.App.Tests;

public class TreeTabViewModelTests
{
    /// <summary>root(450) = a(300){sub(250){f1 150, f2 100}, fa 50} + b(100){fb 100} + c.txt(50).</summary>
    private static TreeTabViewModel CreateTree()
    {
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\root")
            .AddFile(@"C:\root\a\sub\f1", 150)
            .AddFile(@"C:\root\a\sub\f2", 100)
            .AddFile(@"C:\root\a\fa", 50)
            .AddFile(@"C:\root\b\fb", 100)
            .AddFile(@"C:\root\c.txt", 50);
        return new TreeTabViewModel(TreeFake.Scan(fs, @"C:\root").Root);
    }

    [Fact]
    public void Rows_AreSortedBySizeDescending()
    {
        var vm = CreateTree();
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal(["a", "b", "c.txt"], vm.Rows.Select(r => r.Name));
    }

    [Fact]
    public void Rows_SortTiesBreakByNameOrdinal()
    {
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\r")
            .AddFile(@"C:\r\zeta\f", 100)
            .AddFile(@"C:\r\alpha\g", 100);
        var vm = new TreeTabViewModel(TreeFake.Scan(fs, @"C:\r").Root);
        Assert.Equal(["alpha", "zeta"], vm.Rows.Select(r => r.Name));
    }

    [Fact]
    public void PercentOfParent_IsShareOfDirectParentTotal()
    {
        var vm = CreateTree();
        Assert.Equal("66.7%", vm.Rows[0].PercentOfParentText);
        Assert.Equal("22.2%", vm.Rows[1].PercentOfParentText);
        Assert.Equal("11.1%", vm.Rows[2].PercentOfParentText);
    }

    [Fact]
    public void PercentOfParent_ZeroSizeParent_ShowsZero()
    {
        var fs = new TreeFake.FileSystem().AddDirectory(@"C:\empty").AddDirectory(@"C:\empty\d");
        var vm = new TreeTabViewModel(TreeFake.Scan(fs, @"C:\empty").Root);
        Assert.Equal("0%", Assert.Single(vm.Rows).PercentOfParentText);
    }

    [Fact]
    public void FileCount_IsRecursive_ForFolders_AndOneForFiles()
    {
        var vm = CreateTree();
        Assert.Equal("3", vm.Rows[0].FileCountText); // a: f1, f2, fa
        Assert.Equal("1", vm.Rows[1].FileCountText); // b: fb
        Assert.Equal("1", vm.Rows[2].FileCountText); // c.txt
    }

    [Fact]
    public void SizeText_MatchesSharedDisplayFormat()
    {
        var vm = CreateTree();
        Assert.Equal("300 B", vm.Rows[0].SizeText);
        Assert.Equal("300 bytes", vm.Rows[0].SizeToolTip);
    }

    [Fact]
    public void ModifiedText_ShowsEntryTime_AndUnknownAsDash()
    {
        var vm = CreateTree();
        Assert.Equal(
            TreeFake.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            vm.Rows[0].ModifiedText);

        var fs = new TreeFake.FileSystem().AddFile(@"C:\r\f", 1, modified: DateTimeOffset.MinValue);
        var unknown = new TreeTabViewModel(TreeFake.Scan(fs, @"C:\r").Root);
        Assert.Equal("—", Assert.Single(unknown.Rows).ModifiedText);
    }

    [Fact]
    public void Expand_ShowsChildrenSortedAtNextDepth_Collapse_RemovesThem()
    {
        var vm = CreateTree();
        var rowA = vm.Rows[0];

        vm.Toggle(rowA);
        Assert.Equal(5, vm.Rows.Count);
        Assert.Equal(["a", "sub", "fa", "b", "c.txt"], vm.Rows.Select(r => r.Name));
        Assert.Equal(1, vm.Rows[1].Depth);
        Assert.Equal(1, vm.Rows[2].Depth);
        Assert.True(vm.Rows[0].IsExpanded);

        vm.Toggle(vm.Rows[0]);
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal(["a", "b", "c.txt"], vm.Rows.Select(r => r.Name));
        Assert.False(vm.Rows[0].IsExpanded);
    }

    [Fact]
    public void Toggle_OnFileOrEmptyFolder_IsNoOp()
    {
        var vm = CreateTree();
        vm.Toggle(vm.Rows[2]); // c.txt
        Assert.Equal(3, vm.Rows.Count);

        var fs = new TreeFake.FileSystem().AddDirectory(@"C:\e").AddDirectory(@"C:\e\nothing");
        var empty = new TreeTabViewModel(TreeFake.Scan(fs, @"C:\e").Root);
        empty.Toggle(empty.Rows[0]);
        Assert.Single(empty.Rows);
    }

    [Fact]
    public void ExpansionState_SurvivesDrillDown()
    {
        var vm = CreateTree();
        vm.Toggle(vm.Rows[0]);       // expand a
        vm.Toggle(vm.Rows[1]);       // expand sub
        Assert.Equal(7, vm.Rows.Count);

        vm.NavigateInto(vm.Rows[0].Node); // drill into a; sub stays expanded
        Assert.Equal(4, vm.Rows.Count);
        Assert.Equal(["sub", "f1", "f2", "fa"], vm.Rows.Select(r => r.Name));
        Assert.True(vm.Rows[0].IsExpanded);
        Assert.Equal(1, vm.Rows[1].Depth);

        vm.Toggle(vm.Rows[0]);       // collapse sub inside a
        Assert.Equal(["sub", "fa"], vm.Rows.Select(r => r.Name));
        Assert.Equal(0, vm.Rows[1].Depth);
    }

    [Fact]
    public void Open_OnFolder_DrillsIn_AndBreadcrumbTracksPath()
    {
        var vm = CreateTree();
        vm.Toggle(vm.Rows[0]);
        vm.Open(vm.Rows[1]); // sub

        Assert.Equal(@"C:\root\a\sub", vm.CurrentFolderPath);
        Assert.Equal([@"C:\root", "a", "sub"], vm.Breadcrumb.Select(b => b.Label));
        Assert.Equal(["f1", "f2"], vm.Rows.Select(r => r.Name));
    }

    [Fact]
    public void Open_OnFile_DoesNothing()
    {
        var vm = CreateTree();
        vm.Open(vm.Rows[2]); // c.txt
        Assert.Equal(@"C:\root", vm.CurrentFolderPath);
        Assert.Equal(3, vm.Rows.Count);
    }

    [Fact]
    public void BreadcrumbSegment_NavigatesBackToAncestor()
    {
        var vm = CreateTree();
        vm.NavigateInto(vm.Rows[0].Node); // into a
        vm.Breadcrumb[0].GoCommand.Execute(null);

        Assert.Equal(@"C:\root", vm.CurrentFolderPath);
        Assert.Single(vm.Breadcrumb);
        Assert.Equal(3, vm.Rows.Count);
    }

    [Fact]
    public void Selection_OnSameNode_SurvivesRebuild()
    {
        var vm = CreateTree();
        vm.SelectedRow = vm.Rows[2]; // c.txt

        vm.Toggle(vm.Rows[0]); // rebuild
        Assert.NotNull(vm.SelectedRow);
        Assert.Equal("c.txt", vm.SelectedRow!.Node.Name);
    }

    [Fact]
    public void EmptyScan_ShowsEmptyList()
    {
        var fs = new TreeFake.FileSystem().AddDirectory(@"C:\e");
        var vm = new TreeTabViewModel(TreeFake.Scan(fs, @"C:\e").Root);
        Assert.True(vm.IsEmpty);
        Assert.Empty(vm.Rows);
    }
}
