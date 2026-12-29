using Ballast.Core.Platform;
using Ballast.Core.Settings;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

public sealed class TargetsServiceTests
{
    private sealed class FakePlatform : IPlatformServices
    {
        public required IReadOnlyList<DriveModel> Drives { get; init; }
        public required IReadOnlyList<QuickTarget> Quick { get; init; }

        public IReadOnlyList<DriveModel> GetDrives() => Drives;

        public IReadOnlyList<QuickTarget> GetQuickTargets() => Quick;

        public bool SupportsTrash => false;

        public TrashQuota? GetTrashQuota(string volumeRoot) => null;

        public IReadOnlyList<TrashMoveResultItem> MoveToTrash(IReadOnlyList<string> paths) => [];

        public RestoreResult RestoreFromTrash(string trashDestination) => new(trashDestination, null, "not supported");

        public PermanentDeleteResult PermanentDelete(string path) => new(path, false, "not supported");

        public bool RevealInShell(string path) => false;
    }

    private static DriveModel Drive(long total, long free) => new("C:\\", "System", total, free);

    [Fact]
    public void Drives_CarryUsageNumbers_AndThresholdLevels()
    {
        // total 1000: used 690 -> ok, 750 -> warn, 950 -> full
        var platform = new FakePlatform
        {
            Drives = [Drive(1000, 310), Drive(1000, 250), Drive(1000, 50)],
            Quick = [new QuickTarget("Downloads", "C:\\Users\\u\\Downloads")],
        };

        var store = new SettingsStore(Path.Combine(Path.GetTempPath(), $"ballast-test-{Guid.NewGuid():N}", "settings.json"));
        var service = new TargetsService(platform, store, NewHistory());
        var targets = service.Get();

        Assert.Equal(["ok", "warn", "full"], targets.Drives.Select(d => d.UsageLevel).ToList());
        Assert.Equal(690, targets.Drives[0].UsedBytes);
        Assert.Equal(0.69, targets.Drives[0].UsedFraction, precision: 3);
        Assert.Equal("Downloads", targets.QuickTargets.Single().Label);

        // round trip: save recents through the store, service reflects them
        store.Save(store.Load().WithRecentTarget("C:\\data").WithRecentTarget("D:\\stuff"));
        var withRecents = service.Get();
        Assert.Equal(["D:\\stuff", "C:\\data"], withRecents.RecentTargets);
    }

    [Fact]
    public void ZeroCapacityDrive_DegradesGracefully()
    {
        var platform = new FakePlatform { Drives = [Drive(0, 0)], Quick = [] };
        var service = new TargetsService(
            platform,
            new SettingsStore(Path.Combine(Path.GetTempPath(), $"ballast-test-{Guid.NewGuid():N}", "settings.json")),
            NewHistory());

        var targets = service.Get();
        var drive = targets.Drives.Single();
        Assert.Equal(0, drive.UsedFraction);
        Assert.Equal("ok", drive.UsageLevel);
    }

    [Fact]
    public void Recents_PersistAcrossStoreInstances()
    {
        var file = Path.Combine(Path.GetTempPath(), $"ballast-test-{Guid.NewGuid():N}", "settings.json");
        var platform = new FakePlatform { Drives = [], Quick = [] };

        var writer = new SettingsStore(file);
        new TargetsService(platform, writer, NewHistory()).Get(); // initial load, defaults
        writer.Save(writer.Load().WithRecentTarget("C:\\first"));
        writer.Save(writer.Load().WithRecentTarget("C:\\second"));

        var reader = new SettingsStore(file);
        var targets = new TargetsService(platform, reader, NewHistory()).Get();
        Assert.Equal(["C:\\second", "C:\\first"], targets.RecentTargets);

        TryDelete(Path.GetDirectoryName(file)!);
    }

    [Fact]
    public void Targets_CarryScanHistoryRows()
    {
        var platform = new FakePlatform { Drives = [], Quick = [] };
        var history = new HistoryStore(Path.Combine(Path.GetTempPath(), $"ballast-test-{Guid.NewGuid():N}", "history.json"));
        history.Append(new HistoryEntry("C:\\old", DateTimeOffset.UtcNow, 5000, "completed", 10, 2, 300));
        history.Append(new HistoryEntry("C:\\new", DateTimeOffset.UtcNow, 1000, "cancelled", 1, 0, 5));

        var targets = new TargetsService(platform, new SettingsStore(Path.Combine(Path.GetTempPath(), $"ballast-test-{Guid.NewGuid():N}", "settings.json")), history).Get();

        Assert.Equal(2, targets.History.Count);
        Assert.Equal("C:\\new", targets.History[0].Path); // newest first
        Assert.Equal("cancelled", targets.History[0].Status);
        Assert.Equal(1000, targets.History[0].DurationMs);
    }

    private static HistoryStore NewHistory() =>
        new(Path.Combine(Path.GetTempPath(), $"ballast-test-{Guid.NewGuid():N}", "history.json"));

    private static void TryDelete(string directory)
    {
        // Temp dirs created by this test only — safe per the safety rules.
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch
        {
            // best effort cleanup
        }
    }
}
