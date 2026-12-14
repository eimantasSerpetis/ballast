using Ballast.Core.Platform;
using Ballast.Core.Settings;

namespace Ballast.WebApi;

/// <summary>Assembles the Home screen payload: drives + quick targets + persisted recents + scan history.</summary>
public sealed class TargetsService(IPlatformServices platform, SettingsStore store, HistoryStore history)
{
    public Dtos.TargetsDto Get()
    {
        var drives = platform.GetDrives()
            .Select(d => new Dtos.DriveDto(
                d.RootPath,
                d.VolumeLabel,
                d.UsedBytes,
                d.TotalBytes,
                d.TotalBytes > 0 ? (double)d.UsedBytes / d.TotalBytes : 0,
                UsageLevel(d.TotalBytes > 0 ? (double)d.UsedBytes / d.TotalBytes : 0)))
            .ToList();

        var quickTargets = platform.GetQuickTargets()
            .Select(q => new Dtos.QuickTargetDto(q.Label, q.Path))
            .ToList();

        var recents = store.Load().RecentTargets ?? [];

        var historyRows = history.Load()
            .Select(e => new Dtos.HistoryEntryDto(e.Path, e.StartedUtc, e.DurationMs, e.Status, e.Files, e.Folders, e.Bytes))
            .ToList();

        return new Dtos.TargetsDto(drives, quickTargets, recents, historyRows);
    }

    /// <summary>Threshold categories mirroring the App's DriveRowViewModel (decision 48).</summary>
    public static string UsageLevel(double fraction) =>
        fraction < 0.7 ? "ok" :
        fraction < 0.9 ? "warn" : "full";
}
