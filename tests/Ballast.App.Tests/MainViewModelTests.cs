using Ballast.App.ViewModels;
using Ballast.Core.Cleanup;
using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Ballast.Core.Scanning;

namespace Ballast.App.Tests;

public class MainViewModelTests
{
    private static readonly DriveModel TestDrive = new("C:\\", "System", 931_000_000_000, 519_000_000_000);

    private static ShellViewModel CreateShell(
        Func<string, IProgress<ScanProgress>, CancellationToken, ScanResult> scan) =>
        new(new FakePlatformServices([TestDrive]), scan, new ImmediateDispatcher(),
            () => Task.FromResult<string?>(null));

    private static void WaitUntil(Func<bool> condition, int timeoutMilliseconds = 5000)
    {
        for (var waited = 0; waited < timeoutMilliseconds; waited += 20)
        {
            if (condition())
            {
                return;
            }

            Thread.Sleep(20);
        }

        Assert.True(condition(), "Condition was not met within the timeout.");
    }

    private static ScanSummary Summary() => new("C:\\root", 5, 2, 450, 0);

    [Fact]
    public void WithoutTreeRoot_HasNoTree_AndNoRescan()
    {
        var main = new MainViewModel(Summary(), [DriveRowViewModel.From(TestDrive)]);
        Assert.False(main.HasTree);
        Assert.Null(main.Tree);
        Assert.Null(main.ReScanCommand);
        Assert.Empty(main.SkippedDetails);
    }

    [Fact]
    public void TreeTab_IsBuiltFromTheScanResultTree()
    {
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\root")
            .AddFile(@"C:\root\a", 10)
            .AddFile(@"C:\root\b", 20);
        var result = TreeFake.Scan(fs, @"C:\root");
        var main = new MainViewModel(
            Summary(),
            [DriveRowViewModel.From(TestDrive)],
            treeRoot: result.Root,
            skippedDetails: result.Errors,
            reScan: () => { });

        Assert.True(main.HasTree);
        Assert.NotNull(main.Tree);
        Assert.Equal(["b", "a"], main.Tree!.Rows.Select(r => r.Name));
        Assert.Equal([@"C:\root"], main.Tree.Breadcrumb.Select(b => b.Label));
        Assert.Equal(@"C:\root", main.Tree.CurrentFolderPath);
    }

    [Fact]
    public void SkippedDetails_AreFormatted_AndToggle()
    {
        var main = new MainViewModel(
            Summary(),
            [DriveRowViewModel.From(TestDrive)],
            skippedDetails:
            [
                new ScanError(@"C:\root\locked", ScanErrorKind.AccessDenied, "denied"),
            ]);

        Assert.Equal([@"C:\root\locked — AccessDenied"], main.SkippedDetails);
        Assert.False(main.IsSkippedDetailsVisible);
        main.ToggleSkippedDetailsCommand.Execute(null);
        Assert.True(main.IsSkippedDetailsVisible);
        main.ToggleSkippedDetailsCommand.Execute(null);
        Assert.False(main.IsSkippedDetailsVisible);
    }

    [Fact]
    public void LocateFromLargestTab_SwitchesToTree_AndDrillsToRow()
    {
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\root")
            .AddFile(@"C:\root\videos\big.mp4", 500)
            .AddFile(@"C:\root\docs\small.txt", 5);
        var result = TreeFake.Scan(fs, @"C:\root");
        var main = new MainViewModel(Summary(), [DriveRowViewModel.From(TestDrive)], treeRoot: result.Root);

        Assert.True(main.HasLargest);
        main.SelectedTabIndex = 2; // user is on the Largest tab

        // Locate a file: Tree tab navigates to its parent folder and becomes active.
        main.Largest!.Locate(main.Largest.Files.Single(f => f.Name == "big.mp4"));
        Assert.Equal(0, main.SelectedTabIndex);
        Assert.Equal(@"C:\root\videos", main.Tree!.CurrentFolderPath);

        // Locate a folder row: drills into the folder itself.
        main.Largest.Locate(main.Largest.Folders.Single(f => f.Name == "docs"));
        Assert.Equal(@"C:\root\docs", main.Tree.CurrentFolderPath);
    }

    [Fact]
    public void TreeFilterIndicator_TracksLargestChips()
    {
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\root")
            .AddFile(@"C:\root\a.mp4", 100);
        var result = TreeFake.Scan(fs, @"C:\root");
        var main = new MainViewModel(Summary(), [DriveRowViewModel.From(TestDrive)], treeRoot: result.Root);

        Assert.False(main.HasTreeFilters);
        Assert.Equal("", main.TreeFilterIndicatorText);

        main.Largest!.MinSizeText = "50B";
        main.Largest.ApplyFiltersCommand.Execute(null);

        Assert.True(main.HasTreeFilters);
        Assert.Contains("size", main.TreeFilterIndicatorText, StringComparison.Ordinal);

        main.Largest.RemoveChip("size");
        Assert.False(main.HasTreeFilters);
    }

    [Fact]
    public void WithoutTreeRoot_HasNoLargest_AndNoIndicator()
    {
        var main = new MainViewModel(Summary(), [DriveRowViewModel.From(TestDrive)]);
        Assert.False(main.HasLargest);
        Assert.Null(main.Largest);
        Assert.False(main.HasTreeFilters);
    }

    [Fact]
    public void SuggestionsTab_IsBuiltWithTheTree_AndAbsentWithout()
    {
        var main = new MainViewModel(Summary(), [DriveRowViewModel.From(TestDrive)]);
        Assert.False(main.HasSuggestions);
        Assert.Null(main.Suggestions);

        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\root\Temp")
            .AddFile(@"C:\root\Temp\a.tmp", 10);
        var result = TreeFake.Scan(fs, @"C:\root");
        var withTree = new MainViewModel(Summary(), [DriveRowViewModel.From(TestDrive)], treeRoot: result.Root);
        Assert.True(withTree.HasSuggestions);
        Assert.NotNull(withTree.Suggestions);
    }

    [Fact]
    public void AddToQueue_HandsCheckedSuggestionsToQueue_AndSwitchesToTheQueueTab()
    {
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\root\Windows\Temp")
            .AddFile(@"C:\root\Windows\Temp\a.tmp", 100);
        var result = TreeFake.Scan(fs, @"C:\root");
        var services = new FakePlatformServices(TestDrive);
        var main = new MainViewModel(
            Summary(),
            [DriveRowViewModel.From(TestDrive)],
            treeRoot: result.Root,
            platformServices: services,
            protectedPaths: services);

        Assert.True(main.HasSuggestions);
        var item = main.Suggestions!.Groups.SelectMany(g => g.Items).Single();
        item.IsChecked = true;
        Assert.Equal(0, main.SelectedTabIndex); // user is on the Suggestions tab

        main.Suggestions.AddToQueueCommand.Execute(null);

        var entry = Assert.Single(main.Queue!.Entries);
        Assert.Equal(item.Item.FullPath, entry.Entry.FullPath);
        Assert.True(main.Queue.HasEntries);
        Assert.Equal(MainViewModel.QueueTabIndex, main.SelectedTabIndex); // landed on the Queue tab
    }

    [Fact]
    public void ReScanCommand_RestartsTheScanOfTheSameRoot()
    {
        var scanCount = 0;
        var shell = CreateShell((_, _, _) =>
        {
            Interlocked.Increment(ref scanCount);
            return ScanResultFactory.Create("C:\\root", 5, 2, 0);
        });

        shell.StartScan("C:\\root");
        WaitUntil(() => shell.CurrentPage is MainViewModel);
        var main = Assert.IsType<MainViewModel>(shell.CurrentPage);

        main.ReScanCommand!.Execute(null);
        WaitUntil(() => Volatile.Read(ref scanCount) >= 2);
        Assert.Equal(2, Volatile.Read(ref scanCount));
        WaitUntil(() => shell.CurrentPage is MainViewModel);
    }

    private static QueueTabViewModel CreateQueue(FakePlatformServices services, params CleanupEntry[] entries)
    {
        var queue = new QueueTabViewModel(services, services, new ImmediateDispatcher(), "fake-action-log.jsonl");
        queue.AddEntries(entries);
        return queue;
    }

    private static CleanupEntry Entry(string path) => new(
        FullPath: path,
        IsDirectory: false,
        Bytes: 10,
        RuleId: "test-rule",
        RuleDescription: "test rule",
        Risk: SuggestionRisk.Safe);

    [Fact]
    public void QueueGuard_FiresOnlyWithANonEmptyQueue()
    {
        var scans = new List<string>();
        var services = new FakePlatformServices(TestDrive);
        var emptyQueueMain = new MainViewModel(
            Summary(), [DriveRowViewModel.From(TestDrive)],
            queue: CreateQueue(services),
            startScan: scans.Add);
        Assert.False(emptyQueueMain.QueueGuardRequired);

        emptyQueueMain.SelectedSidebarDrive = emptyQueueMain.Drives[0];
        emptyQueueMain.ScanSelectedDriveCommand.Execute(null);

        // No queue entries: scan starts immediately, no confirmation needed.
        Assert.Equal(["C:\\"], scans);

        var filledQueueMain = new MainViewModel(
            Summary(), [DriveRowViewModel.From(TestDrive)],
            queue: CreateQueue(services, Entry(@"C:\root\a.tmp")),
            startScan: scans.Add);
        Assert.True(filledQueueMain.QueueGuardRequired);
    }

    [Fact]
    public void GuardedScan_WaitsForConfirmation_AndStartsOnlyOnResolveTrue()
    {
        var scans = new List<string>();
        var services = new FakePlatformServices(TestDrive);
        var confirmations = 0;
        var main = new MainViewModel(
            Summary(), [DriveRowViewModel.From(TestDrive)],
            queue: CreateQueue(services, Entry(@"C:\root\a.tmp")),
            startScan: scans.Add);
        main.ScanConfirmationRequired += () => confirmations++;

        main.SelectedSidebarDrive = main.Drives[0];
        main.ScanSelectedDriveCommand.Execute(null);

        Assert.Equal(1, confirmations);
        Assert.True(main.HasPendingScanConfirmation);
        Assert.Equal("C:\\", main.PendingScanPath);
        Assert.Empty(scans); // no scan until the user confirms

        main.ResolveScanConfirmation(true);

        Assert.False(main.HasPendingScanConfirmation);
        Assert.Equal(["C:\\"], scans);
    }

    [Fact]
    public void ResolveScanConfirmation_False_StartsNoScan_QueueIntact()
    {
        var scans = new List<string>();
        var services = new FakePlatformServices(TestDrive);
        var queue = CreateQueue(services, Entry(@"C:\root\a.tmp"));
        var main = new MainViewModel(
            Summary(), [DriveRowViewModel.From(TestDrive)],
            queue: queue,
            startScan: scans.Add);

        main.SelectedSidebarDrive = main.Drives[0];
        main.ScanSelectedDriveCommand.Execute(null);
        main.ResolveScanConfirmation(false);

        Assert.Empty(scans);
        Assert.False(main.HasPendingScanConfirmation);
        Assert.Same(queue, main.Queue);
        Assert.True(queue.HasEntries); // cancelled scan keeps the queue intact
    }

    [Fact]
    public void ConfirmationText_ContainsTheQueueCount()
    {
        var services = new FakePlatformServices(TestDrive);
        var main = new MainViewModel(
            Summary(), [DriveRowViewModel.From(TestDrive)],
            queue: CreateQueue(services, Entry(@"C:\a"), Entry(@"C:\b"), Entry(@"C:\c")));

        Assert.Contains("3 items", main.ConfirmationText, StringComparison.Ordinal);
        Assert.Contains("kept", main.ConfirmationText, StringComparison.Ordinal);
    }

    [Fact]
    public void SelectedTabContent_MapsPerSelectedTabIndex()
    {
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\root")
            .AddFile(@"C:\root\a", 10);
        var result = TreeFake.Scan(fs, @"C:\root");
        var services = new FakePlatformServices(TestDrive);
        var main = new MainViewModel(
            Summary(), [DriveRowViewModel.From(TestDrive)],
            treeRoot: result.Root,
            queue: CreateQueue(services, Entry(@"C:\root\a")));

        Assert.Equal(["Tree", "Treemap", "Largest", "Suggestions", "Queue"], main.Tabs);
        Assert.Equal(0, main.SelectedTabIndex);
        Assert.NotNull(main.Tree);
        Assert.Same(main.Tree, main.SelectedTabContent);

        main.SelectedTabIndex = 1;
        Assert.NotNull(main.Treemap);
        Assert.Same(main.Treemap, main.SelectedTabContent);
        main.SelectedTabIndex = 2;
        Assert.NotNull(main.Largest);
        Assert.Same(main.Largest, main.SelectedTabContent);
        main.SelectedTabIndex = 3;
        Assert.NotNull(main.Suggestions);
        Assert.Same(main.Suggestions, main.SelectedTabContent);
        main.SelectedTabIndex = MainViewModel.QueueTabIndex;
        Assert.NotNull(main.Queue);
        Assert.Same(main.Queue, main.SelectedTabContent);
    }

    [Fact]
    public void SummaryText_ContainsTargetSizeCounts_AndDurationWhenSet()
    {
        var withoutDuration = new ScanSummary("C:\\root", 5, 2, 450, 0).SummaryText;
        Assert.Contains(@"C:\root", withoutDuration, StringComparison.Ordinal);
        Assert.Contains("450", withoutDuration, StringComparison.Ordinal);
        Assert.Contains("5 files", withoutDuration, StringComparison.Ordinal);
        Assert.Contains("2 folders", withoutDuration, StringComparison.Ordinal);
        Assert.DoesNotContain("scanned in", withoutDuration, StringComparison.Ordinal);

        var withDuration = new ScanSummary("C:\\root", 5, 2, 450, 0, TimeSpan.FromSeconds(3)).SummaryText;
        Assert.Contains("scanned in", withDuration, StringComparison.Ordinal);
        Assert.Contains("3", withDuration, StringComparison.Ordinal);
    }

    [Fact]
    public void CompactLayout_Toggles_MapSidebarVisibility()
    {
        var main = new MainViewModel(Summary(), [DriveRowViewModel.From(TestDrive)]);

        // Wide window: full sidebar visible, no slim strip.
        Assert.False(main.IsCompactLayout);
        Assert.True(main.IsSidebarExpanded);
        Assert.True(main.ShowFullSidebar);
        Assert.False(main.ShowSlimSidebar);

        // Narrow window with the sidebar collapsed: slim strip replaces the full sidebar.
        main.IsCompactLayout = true;
        main.IsSidebarExpanded = false;
        Assert.False(main.ShowFullSidebar);
        Assert.True(main.ShowSlimSidebar);

        main.ToggleSidebarCommand.Execute(null);
        Assert.True(main.IsSidebarExpanded);
        Assert.True(main.ShowFullSidebar);
        Assert.False(main.ShowSlimSidebar);

        main.ToggleSidebarCommand.Execute(null);
        Assert.False(main.IsSidebarExpanded);
        Assert.False(main.ShowFullSidebar);
        Assert.True(main.ShowSlimSidebar);
    }
}
