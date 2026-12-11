using Ballast.Core.Platform;
using Ballast.Core.Scanning;

namespace Ballast.App.ViewModels;

/// <summary>Marshals scan-completion work back to the UI thread (Avalonia implementation in App wiring).</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

/// <summary>
/// Owns the screen flow Target → Progress → Main (decision 15). Runs the scan on a background
/// worker via <see cref="Scanner"/>, keeps the UI thread free, and always leaves a way back:
/// cancel returns to Target, a completed (or faulted) scan lands on Main.
/// </summary>
public sealed class ShellViewModel : ViewModelBase
{
    private readonly Func<string, IProgress<ScanProgress>, CancellationToken, ScanResult> _scan;
    private readonly IUiDispatcher _dispatcher;
    private readonly Action<string>? _openLog;

    public ShellViewModel(
        IPlatformServices platformServices,
        Func<string, IProgress<ScanProgress>, CancellationToken, ScanResult> scan,
        IUiDispatcher dispatcher,
        Func<Task<string?>> browseFolder,
        Action<string>? openLog = null)
    {
        _scan = scan;
        _dispatcher = dispatcher;
        _openLog = openLog;

        var drives = platformServices.GetDrives().Select(DriveRowViewModel.From).ToList();
        Target = new TargetViewModel(StartScan, browseFolder);
        foreach (var drive in drives)
        {
            Target.AddDrive(drive);
        }

        TargetDrives = drives;
        CurrentPage = Target;
    }

    /// <summary>Screen 1 — also the app's empty state.</summary>
    public TargetViewModel Target { get; }

    /// <summary>Drives for the main window's sidebar (same rows as the target screen).</summary>
    public IReadOnlyList<DriveRowViewModel> TargetDrives { get; }

    public ViewModelBase CurrentPage { get; private set; }

    /// <summary>Starts a scan of <paramref name="path"/> on a background worker.</summary>
    public void StartScan(string path)
    {
        var cts = new CancellationTokenSource();

        var progressViewModel = new ProgressViewModel(path, () => cts.Cancel());
        // Created on the UI thread: Progress<T> marshals reports back through the UI sync context.
        var progress = new Progress<ScanProgress>(progressViewModel.Observe);
        CurrentPage = progressViewModel;
        RaisePropertyChanged(nameof(CurrentPage));

        _ = Task.Run(() => _scan(path, progress, cts.Token), CancellationToken.None)
            .ContinueWith(
                t => _dispatcher.Post(() => OnScanFinished(path, t)),
                TaskScheduler.Default);
    }

    private void OnScanFinished(string path, Task<ScanResult> task)
    {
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
                Skipped: result.Statistics.Errors);
            CurrentPage = new MainViewModel(
                summary,
                TargetDrives,
                treeRoot: result.Root,
                skippedDetails: result.Errors,
                reScan: () => StartScan(path),
                openLog: _openLog);
        }

        RaisePropertyChanged(nameof(CurrentPage));
    }
}
