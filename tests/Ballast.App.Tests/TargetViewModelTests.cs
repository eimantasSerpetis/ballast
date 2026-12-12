using Ballast.App.ViewModels;
using Ballast.Core.Platform;

namespace Ballast.App.Tests;

public class TargetViewModelTests
{
    private static readonly DriveModel TestDrive = new("C:\\", "System", 931_000_000_000, 519_000_000_000);

    private static TargetViewModel CreateTarget(
        IReadOnlyList<QuickTarget>? quickTargets = null,
        IReadOnlyList<string>? recentTargets = null,
        Action<IReadOnlyList<string>>? onRecentsChanged = null,
        List<string>? startedScans = null)
    {
        startedScans ??= [];
        return new TargetViewModel(
            path => startedScans.Add(path),
            () => Task.FromResult<string?>(null),
            quickTargets,
            recentTargets,
            onRecentsChanged);
    }

    [Fact]
    public void QuickTargets_RenderOnlyForProvidedTargets()
    {
        var target = CreateTarget(
        [
            new QuickTarget("Downloads", @"C:\Users\u\Downloads"),
            new QuickTarget("Desktop", @"C:\Users\u\Desktop"),
        ]);

        Assert.Equal(2, target.QuickTargets.Count);
        Assert.Equal(@"C:\Users\u\Downloads", target.QuickTargets[0].Path);
        Assert.Equal(@"C:\Users\u\Desktop", target.QuickTargets[1].Path);
    }

    [Fact]
    public void QuickTargetChip_ScanCommandStartsTheScan()
    {
        var scans = new List<string>();
        var target = CreateTarget(
            [new QuickTarget("Downloads", @"C:\Users\u\Downloads")],
            startedScans: scans);

        target.QuickTargets[0].ScanCommand.Execute(null);

        Assert.Equal([@"C:\Users\u\Downloads"], scans);
    }

    [Fact]
    public void RecordRecent_AddsNewestFirst_AndInvokesThePersistCallback()
    {
        var saved = new List<IReadOnlyList<string>>();
        var target = CreateTarget(onRecentsChanged: saved.Add);

        target.RecordRecent(@"C:\first");
        target.RecordRecent(@"C:\second");

        Assert.Equal([@"C:\second", @"C:\first"], target.Recents.Select(c => c.Path));
        Assert.Equal(
            [new[] { @"C:\first" }, new[] { @"C:\second", @"C:\first" }],
            saved.Select(s => s.ToArray()));
    }

    [Fact]
    public void RecordRecent_DedupesCaseInsensitively_AndMovesToTheFront()
    {
        var target = CreateTarget();
        target.RecordRecent(@"C:\first");
        target.RecordRecent(@"C:\second");
        target.RecordRecent(@"c:\FIRST");

        Assert.Equal(2, target.Recents.Count);
        Assert.Equal(@"c:\FIRST", target.Recents[0].Path);
        Assert.Equal(@"C:\second", target.Recents[1].Path);
    }

    [Fact]
    public void RecordRecent_CapsAtFiveEntries()
    {
        var target = CreateTarget();
        for (var i = 1; i <= 7; i++)
        {
            target.RecordRecent($@"C:\drive{i}");
        }

        Assert.Equal(5, target.Recents.Count);
        Assert.Equal(
            [@"C:\drive7", @"C:\drive6", @"C:\drive5", @"C:\drive4", @"C:\drive3"],
            target.Recents.Select(c => c.Path));
    }

    [Fact]
    public void RecordRecent_BlankPathIsIgnored()
    {
        var target = CreateTarget();

        target.RecordRecent("   ");

        Assert.Empty(target.Recents);
    }

    [Fact]
    public void ScanDrive_StartsTheScanOfTheDrive()
    {
        var scans = new List<string>();
        var target = CreateTarget(startedScans: scans);
        var drive = DriveRowViewModel.From(TestDrive);

        target.ScanDrive(drive);

        Assert.Equal(["C:\\"], scans);
    }

    [Fact]
    public void AppRecentLimit_MatchesCoreMax()
    {
        Assert.Equal(Ballast.Core.Settings.AppSettings.MaxRecentTargets, TargetViewModel.AppRecentLimit);
    }
}
