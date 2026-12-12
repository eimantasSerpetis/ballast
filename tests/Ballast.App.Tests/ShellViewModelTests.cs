using Ballast.App.ViewModels;
using Ballast.Core.Cleanup;
using Ballast.Core.Platform;
using Ballast.Core.Scanning;

namespace Ballast.App.Tests;

public class ShellViewModelTests
{
    private static readonly DriveModel TestDrive = new("C:\\", "System", 931_000_000_000, 519_000_000_000);

    private static ShellViewModel CreateShell(
        DriveModel[] drives,
        Func<string, IProgress<ScanProgress>, CancellationToken, ScanResult> scan,
        ImmediateDispatcher? dispatcher = null,
        Func<Task<string?>>? browse = null)
    {
        return new ShellViewModel(
            new FakePlatformServices(drives),
            scan,
            dispatcher ?? new ImmediateDispatcher(),
            browse ?? (() => Task.FromResult<string?>(null)));
    }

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

    [Fact]
    public void Starts_OnTargetScreen_WithDrivesFromPlatformServices()
    {
        var shell = CreateShell([TestDrive], (_, _, _) => throw new InvalidOperationException());
        Assert.Same(shell.Target, shell.CurrentPage);
        var drive = Assert.Single(shell.Target.Drives);
        Assert.Equal("C:\\", drive.RootPath);
    }

    [Fact]
    public void StartScan_MovesToProgressScreen_WithTitle()
    {
        var shell = CreateShell([TestDrive], (_, _, _) =>
        {
            Thread.Sleep(50);
            return ScanResultFactory.Create("C:\\", 5, 2, 0);
        });

        shell.StartScan("C:\\");

        var progress = Assert.IsType<ProgressViewModel>(shell.CurrentPage);
        Assert.Equal("Scanning C:\\", progress.Title);
    }

    [Fact]
    public void CompletedScan_LandsOnMainScreen_WithSummary()
    {
        var shell = CreateShell([TestDrive], (_, _, _) => ScanResultFactory.Create("D:\\Media", 5, 2, 3));
        shell.StartScan("D:\\Media");

        WaitUntil(() => shell.CurrentPage is MainViewModel);
        var main = Assert.IsType<MainViewModel>(shell.CurrentPage);
        Assert.Equal("D:\\Media", main.ScannedRoot);
        Assert.Equal("D:\\Media", main.BreadcrumbText);
        Assert.Equal("3 items skipped (no access)", main.SkippedText);
        Assert.Contains("5 files", main.StatsText);
    }

    [Fact]
    public void CancelledScan_ReturnsToTargetScreen()
    {
        var shell = CreateShell([TestDrive], (_, _, _) => ScanResultFactory.Create("C:\\", 5, 2, 0, cancelled: true));
        shell.StartScan("C:\\");

        WaitUntil(() => shell.CurrentPage is TargetViewModel);
        Assert.Same(shell.Target, shell.CurrentPage);
    }

    [Fact]
    public void FaultedScan_ReturnsToTargetScreen_NoDeadEnd()
    {
        var shell = CreateShell([TestDrive], (_, _, _) => throw new IOException("disk gone"));
        shell.StartScan("C:\\");

        WaitUntil(() => shell.CurrentPage is TargetViewModel);
    }

    [Fact]
    public void ScanCommand_EnabledOnlyWithATarget_AndStartsScan()
    {
        var shell = CreateShell([TestDrive], (_, _, _) => ScanResultFactory.Create("C:\\", 5, 2, 0));
        var target = shell.Target;

        Assert.False(target.ScanCommand.CanExecute(null));

        target.SelectedDrive = target.Drives[0];
        Assert.True(target.ScanCommand.CanExecute(null));
        Assert.Equal("C:\\", target.ScanTarget);

        target.ScanCommand.Execute(null);
        Assert.IsType<ProgressViewModel>(shell.CurrentPage);
    }

    [Fact]
    public void BrowsedFolder_OverridesDriveSelection_AndDrivesCommandState()
    {
        var shell = CreateShell(
            [TestDrive],
            (_, _, _) => ScanResultFactory.Create(@"C:\Data", 5, 2, 0),
            browse: () => Task.FromResult<string?>(@"C:\Data"));
        var target = shell.Target;

        target.SelectedDrive = target.Drives[0];
        target.BrowseCommand.Execute(null);
        WaitUntil(() => target.FolderPath is not null);

        Assert.Equal(@"C:\Data", target.ScanTarget);
        Assert.True(target.ScanCommand.CanExecute(null));

        target.ScanCommand.Execute(null);
        WaitUntil(() => shell.CurrentPage is MainViewModel);
        Assert.Equal(@"C:\Data", Assert.IsType<MainViewModel>(shell.CurrentPage).ScannedRoot);
    }

    [Fact]
    public void CancelCommand_CancelsTheScan()
    {
        var shell = CreateShell([TestDrive], (_, _, ct) =>
        {
            ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(5));
            return ScanResultFactory.Create("C:\\", 0, 0, 0, cancelled: ct.IsCancellationRequested);
        });

        shell.StartScan("C:\\");
        var progress = Assert.IsType<ProgressViewModel>(shell.CurrentPage);
        progress.CancelCommand.Execute(null);

        WaitUntil(() => shell.CurrentPage is TargetViewModel);
    }

    [Fact]
    public void EveryStartedScan_LandsInRecents_NewestFirst()
    {
        var shell = CreateShell([TestDrive], (_, _, _) => ScanResultFactory.Create("C:\\", 5, 2, 0));

        shell.StartScan("C:\\first");
        shell.StartScan("C:\\second");

        Assert.Equal(
            ["C:\\second", "C:\\first"],
            shell.Target.Recents.Select(c => c.Path));
    }

    [Fact]
    public void DriveList_RefreshesAfterAScan_DrivesAddedAndRemoved()
    {
        var services = new FakePlatformServices(TestDrive);
        var shell = new ShellViewModel(
            services,
            (_, _, _) => ScanResultFactory.Create("C:\\", 5, 2, 0),
            new ImmediateDispatcher(),
            () => Task.FromResult<string?>(null));

        shell.StartScan("C:\\");
        WaitUntil(() => shell.CurrentPage is MainViewModel);
        var firstMain = Assert.IsType<MainViewModel>(shell.CurrentPage);
        Assert.Single(firstMain.Drives, d => d.RootPath == "C:\\");

        // The drive landscape changes between scans: C:\ vanishes, D:\ and E:\ appear.
        services.Drives =
        [
            new DriveModel("D:\\", "Data", 1_000_000_000, 500_000_000),
            new DriveModel("E:\\", "Backup", 2_000_000_000, 1_500_000_000),
        ];

        firstMain.ReScanCommand!.Execute(null);
        WaitUntil(() => shell.CurrentPage is MainViewModel && !ReferenceEquals(shell.CurrentPage, firstMain));

        var secondMain = Assert.IsType<MainViewModel>(shell.CurrentPage);
        Assert.Equal(
            ["D:\\", "E:\\"],
            secondMain.Drives.Select(d => d.RootPath));
        Assert.Equal(
            ["D:\\", "E:\\"],
            shell.Target.Drives.Select(d => d.RootPath));
    }

    [Fact]
    public void CleanupQueue_SurvivesARescan()
    {
        var services = new FakePlatformServices(TestDrive);
        var shell = new ShellViewModel(
            services,
            (_, _, _) => ScanResultFactory.Create("C:\\", 5, 2, 0),
            new ImmediateDispatcher(),
            () => Task.FromResult<string?>(null));

        shell.StartScan("C:\\");
        WaitUntil(() => shell.CurrentPage is MainViewModel);
        var firstMain = Assert.IsType<MainViewModel>(shell.CurrentPage);
        shell.Queue.AddEntries(
        [
            new CleanupEntry(@"C:\root\a.tmp", false, 10, "rule", "desc", Ballast.Core.Rules.SuggestionRisk.Safe),
        ]);
        Assert.True(shell.Queue.HasEntries);

        firstMain.ReScanCommand!.Execute(null);
        WaitUntil(() => shell.CurrentPage is MainViewModel && !ReferenceEquals(shell.CurrentPage, firstMain));

        var secondMain = Assert.IsType<MainViewModel>(shell.CurrentPage);
        Assert.NotNull(secondMain.Queue);
        Assert.Same(shell.Queue, secondMain.Queue);
        Assert.True(shell.Queue.HasEntries);
        Assert.Equal([@"C:\root\a.tmp"], shell.Queue.Entries.Select(e => e.Entry.FullPath));
    }

    [Fact]
    public void GoHome_ReturnsToTarget_AndRecordsTheAbandonedTarget()
    {
        var shell = CreateShell([TestDrive], (_, _, _) => ScanResultFactory.Create("C:\\", 5, 2, 0));

        shell.StartScan("C:\\");
        WaitUntil(() => shell.CurrentPage is MainViewModel);
        var main = Assert.IsType<MainViewModel>(shell.CurrentPage);

        Assert.NotNull(main.NewScanCommand);
        main.NewScanCommand!.Execute(null);

        Assert.Same(shell.Target, shell.CurrentPage);
        Assert.Contains("C:\\", shell.Target.Recents.Select(c => c.Path));
    }
}
