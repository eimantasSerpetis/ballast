using Ballast.Core.Platform;
using Ballast.Core.Scanning;
using Ballast.Platform;

namespace Ballast.App.ViewModels;

/// <summary>Marshals scan-completion work back to the UI thread (Avalonia implementation in App wiring).</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

/// <summary>
/// Owns the screen flow Target → Progress → Main (decision 15). Runs the scan on a background
/// worker via <see cref="Scanner"/>, keeps the UI thread free, and always leaves a way back:
/// cancel returns to Target, a completed (or faulted) scan lands on Main. Slice 15 added the
/// cleanup-queue lifetime (shared across pages, survives every scan — decision 46), [New scan]
/// back to Home, recent-target recording (decision 47) and the sidebar drive refresh.
/// </summary>
public sealed class ShellViewModel : ViewModelBase
{
    private readonly Func<string, IProgress<ScanProgress>, CancellationToken, ScanResult> _scan;
    private readonly IUiDispatcher _dispatcher;
    private readonly Action<string>? _openLog;
    private readonly IPlatformServices _platformServices;
    private readonly List<DriveRowViewModel> _driveRows;

    public ShellViewModel(
        IPlatformServices platformServices,
        Func<string, IProgress<ScanProgress>, CancellationToken, ScanResult> scan,
        IUiDispatcher dispatcher,
        Func<Task<string?>> browseFolder,
        Action<string>? openLog = null,
        IProtectedPathSource? protectedPaths = null,
        string? actionLogPath = null,
        IReadOnlyList<QuickTarget>? quickTargets = null,
        IReadOnlyList<string>? recentTargets = null,
        Action<IReadOnlyList<string>>? saveRecents = null)
    {
        _scan = scan;
        _dispatcher = dispatcher;
        _openLog = openLog;
        _platformServices = platformServices;

        _driveRows = [.. platformServices.GetDrives().Select(DriveRowViewModel.From)];

        Target = new TargetViewModel(
            StartScan,
            browseFolder,
            quickTargets,
            recentTargets,
            saveRecents is null ? null : recents => saveRecents(recents));
        foreach (var drive in _driveRows)
        {
            Target.AddDrive(drive);
        }

        // The cleanup queue outlives every page (decision 46): results are replaced by a new
        // scan, queued entries are self-contained snapshots and are intentionally kept.
        protectedPaths ??= platformServices as IProtectedPathSource;
        Queue = new QueueTabViewModel(
            platformServices,
            protectedPaths ?? PlatformServices.Instance,
            dispatcher,
            actionLogPath ?? BallastPaths.ActionLogPath,
            openLog);

        CurrentPage = Target;
    }

    /// <summary>Screen 1 — also the app's empty state.</summary>
    public TargetViewModel Target { get; }

    /// <summary>Drives for the main window's sidebar (same rows as the target screen).</summary>
    public IReadOnlyList<DriveRowViewModel> TargetDrives => _driveRows;

    /// <summary>Cleanup queue shared by every MainViewModel instance (survives rescans, decision 46).</summary>
    public QueueTabViewModel Queue { get; }

    public ViewModelBase CurrentPage { get; private set; }

    /// <summary>Starts a scan of <paramref name="path"/> on a background worker.</summary>
    public void StartScan(string path)
    {
        // Every started scan becomes a recent target (decision 47), including the abandoned
        // one after [New scan].
        Target.RecordRecent(path);

        var cts = new CancellationTokenSource();
        var started = System.Diagnostics.Stopwatch.StartNew();

        var progressViewModel = new ProgressViewModel(path, () => cts.Cancel());
        // Created on the UI thread: Progress<T> marshals reports back through the UI sync context.
        var progress = new Progress<ScanProgress>(progressViewModel.Observe);
        CurrentPage = progressViewModel;
        RaisePropertyChanged(nameof(CurrentPage));

        _ = Task.Run(() => _scan(path, progress, cts.Token), CancellationToken.None)
            .ContinueWith(
                t => _dispatcher.Post(() => OnScanFinished(path, t, started.Elapsed)),
                TaskScheduler.Default);
    }

    /// <summary>[New scan]: back to the target screen; results are discarded, the queue is kept.</summary>
    public void GoHome()
    {
        CurrentPage = Target;
        RaisePropertyChanged(nameof(CurrentPage));
    }

    private void OnScanFinished(string path, Task<ScanResult> task, TimeSpan duration)
    {
        // Sidebar drive list refreshes after every scan completes (usage changes, drives added/removed).
        RefreshDrives();

        if (!task.IsCompletedSuccessfully)
        {
            // Unexpected scanner failure must not dead-end: go back to Target.
            CurrentPage = Target;
            RaisePropertyChanged(nameof(CurrentPage));
            return;
        }

        var result = task.Result;
        if (result.Cancelled)
        {
            // Cancel returns to Target within ~1s (acceptance criterion).
            CurrentPage = Target;
        }
        else
        {
            var summary = new ScanSummary(
                RootPath: result.Root.FullPath,
                Files: result.Statistics.Files,
                Directories: result.Statistics.Directories,
                TotalBytes: result.Root.TotalSize,
                Skipped: result.Statistics.Errors,
                Duration: duration);
            CurrentPage = new MainViewModel(
                summary,
                _driveRows,
                treeRoot: result.Root,
                skippedDetails: result.Errors,
                reScan: () => StartScan(path),
                openLog: _openLog,
                queue: Queue,
                goHome: GoHome,
                startScan: StartScan);
        }

        RaisePropertyChanged(nameof(CurrentPage));
    }

    /// <summary>Re-enumerates drives: updates usage of known rows in place, adds and removes rows.</summary>
    private void RefreshDrives()
    {
        var drives = _platformServices.GetDrives();
        for (var i = _driveRows.Count - 1; i >= 0; i--)
        {
            var row = _driveRows[i];
            var match = drives.FirstOrDefault(d =>
                string.Equals(d.RootPath, row.RootPath, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                _driveRows.RemoveAt(i);
                Target.Drives.Remove(row);
            }
            else
            {
                row.UpdateUsage(match.UsedBytes, match.TotalBytes);
            }
        }

        foreach (var drive in drives)
        {
            if (_driveRows.Any(r => string.Equals(r.RootPath, drive.RootPath, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var row = DriveRowViewModel.From(drive);
            _driveRows.Add(row);
            Target.AddDrive(row);
        }
    }
}
