using Ballast.App.ViewModels;
using Ballast.Core.Scanning;

namespace Ballast.App.Tests;

public class TreemapTabViewModelTests
{
    /// <summary>root(450) = a(300){sub(250){f1 150, f2 100}, fa 50} + b(100){fb 100} + c.txt(50).</summary>
    private static TreemapTabViewModel CreateTreemap() =>
        new(TreeFake.Scan(CreateFs(), @"C:\root").Root);

    private static TreeFake.FileSystem CreateFs()
    {
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\root")
            .AddFile(@"C:\root\a\sub\f1", 150)
            .AddFile(@"C:\root\a\sub\f2", 100)
            .AddFile(@"C:\root\a\fa", 50)
            .AddFile(@"C:\root\b\fb", 100)
            .AddFile(@"C:\root\c.txt", 50);
        return fs;
    }

    [Fact]
    public void ZoomInto_Folder_ChangesCurrentFolder_AndRaisesZoomRequested()
    {
        var vm = CreateTreemap();
        var folder = vm.CurrentFolder.Children.Single(c => c.Name == "a");
        SizeNode? zoomed = null;
        vm.ZoomRequested += node => zoomed = node;

        vm.ZoomInto(folder);

        Assert.Same(folder, vm.CurrentFolder);
        Assert.Same(folder, zoomed);
        Assert.Equal(folder.FullPath, vm.CurrentFolderPath);
    }

    [Fact]
    public void ZoomInto_File_DoesNothing()
    {
        var vm = CreateTreemap();
        var file = vm.CurrentFolder.Children.Single(c => c.Name == "c.txt");
        SizeNode? zoomed = null;
        vm.ZoomRequested += node => zoomed = node;
        var before = vm.CurrentFolder;

        vm.ZoomInto(file);

        Assert.Same(before, vm.CurrentFolder);
        Assert.Null(zoomed);
    }

    [Fact]
    public void NavigateUp_GoesToParent()
    {
        var vm = CreateTreemap();
        var sub = vm.CurrentFolder.Children.Single(c => c.Name == "a").Children.Single(c => c.Name == "sub");
        vm.ZoomInto(sub);

        vm.NavigateUp();

        Assert.Equal("a", vm.CurrentFolder.Name);
    }

    [Fact]
    public void NavigateUp_AtRoot_StaysAtRoot()
    {
        var vm = CreateTreemap();

        vm.NavigateUp();

        Assert.Equal(@"C:\root", vm.CurrentFolder.FullPath);
    }

    [Fact]
    public void NavigateToBreadcrumb_RootIndex_ReturnsToRoot()
    {
        var vm = CreateTreemap();
        var sub = vm.CurrentFolder.Children.Single(c => c.Name == "a").Children.Single(c => c.Name == "sub");
        vm.ZoomInto(sub);
        Assert.Equal(3, vm.Breadcrumb.Count); // root, a, sub

        vm.NavigateToBreadcrumb(0);

        Assert.Equal(@"C:\root", vm.CurrentFolder.FullPath);
    }

    [Fact]
    public void NavigateToBreadcrumb_MiddleIndex_GoesToThatFolder()
    {
        var vm = CreateTreemap();
        var sub = vm.CurrentFolder.Children.Single(c => c.Name == "a").Children.Single(c => c.Name == "sub");
        vm.ZoomInto(sub);

        vm.NavigateToBreadcrumb(1);

        Assert.Equal("a", vm.CurrentFolder.Name);
    }

    [Fact]
    public void NavigateToBreadcrumb_InvalidIndex_DoesNothing()
    {
        var vm = CreateTreemap();
        var before = vm.CurrentFolder;

        vm.NavigateToBreadcrumb(-1);
        vm.NavigateToBreadcrumb(99);

        Assert.Same(before, vm.CurrentFolder);
    }

    [Fact]
    public void Breadcrumb_RebuildsPerFolder()
    {
        var vm = CreateTreemap();
        Assert.Equal([@"C:\root"], vm.Breadcrumb.Select(c => c.Label).ToList());

        vm.ZoomInto(vm.CurrentFolder.Children.Single(c => c.Name == "a"));

        Assert.Equal([@"C:\root", "a"], vm.Breadcrumb.Select(c => c.Label));
    }

    [Fact]
    public void IsEmpty_TrueForFolderWithoutSizedChildren()
    {
        var fs = new TreeFake.FileSystem().AddDirectory(@"C:\empty").AddFile(@"C:\empty\e.txt", 0);
        var vm = new TreemapTabViewModel(TreeFake.Scan(fs, @"C:\empty").Root);

        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public void IsEmpty_FalseWhenChildrenHaveSize()
    {
        var vm = CreateTreemap();

        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public void SetFolder_DoesNotRaiseZoomRequested()
    {
        var vm = CreateTreemap();
        var folder = vm.CurrentFolder.Children.Single(c => c.Name == "b");
        SizeNode? zoomed = null;
        vm.ZoomRequested += node => zoomed = node;

        vm.SetFolder(folder);

        Assert.Same(folder, vm.CurrentFolder);
        Assert.Null(zoomed);
    }

    [Fact]
    public void Legend_ContainsAllCategoriesPlusFolder()
    {
        var vm = CreateTreemap();

        Assert.Equal(7, vm.Legend.Count); // 6 categories + folder entry
        Assert.Equal(1, vm.Legend.Count(l => l.IsFolder));
        Assert.All(vm.Legend, l => Assert.NotNull(l.Swatch));
    }
}
