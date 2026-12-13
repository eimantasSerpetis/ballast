using System.Diagnostics;
using Ballast.Core.Scanning;

namespace Ballast.WebApi;

public enum ScanStatus
{
    Idle,
    Running,
    Completed,
    Cancelled,
    Failed,
}

/// <summary>Blocking scan delegate, as the App shell uses it (Platform provides the real one).</summary>
public delegate ScanResult ScanRunner(string path, IProgress<ScanProgress> progress, CancellationToken cancellationToken);

/// <summary>
/// Single-scan lifecycle for the prototype API: one scan at a time (second start is refused —
/// the endpoint maps that to 409), live counter snapshots for the SSE stream, a terminal
/// summary, and the resulting in-memory tree for the lazy tree endpoint. Read-only: this
/// class never touches the filesystem itself; all deletion/safety logic stays out of scope.
/// </summary>
public sealed class ScanHost(ScanRunner runner, Action<string>? recordRecent = null)
{
    private readonly object _gate = new();
    private readonly ScanProgressEstimator _estimator = new();
    private readonly Stopwatch _stopwatch = new();

    private ScanStatus _status = ScanStatus.Idle;
    private string? _rootPath;
    private CancellationTokenSource? _cts;
    private ScanProgress? _lastProgress;
    private ThroughputEstimate _estimate;
    private ScanResult? _result;
    private Dtos.ScanSummaryDto? _summary;

    public ScanStatus Status { get { lock (_gate) { return _status; } } }

    /// <summary>Tree of the last finished scan, or null when none has completed yet.</summary>
    public ScanResult? LastResult { get { lock (_gate) { return _result; } } }

    /// <summary>Starts a scan; false when another scan is still running (HTTP 409).</summary>
    public bool TryStart(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        CancellationTokenSource cts;
        lock (_gate)
        {
            if (_status == ScanStatus.Running)
            {
                return false;
            }

            cts = new CancellationTokenSource();
            _cts = cts;
            _status = ScanStatus.Running;
            _rootPath = path;
            _lastProgress = null;
            _estimate = default;
            _result = null;
            _summary = null;
            _stopwatch.Restart();
        }

        recordRecent?.Invoke(path);

        Task.Run(() => Run(path, cts.Token));
        return true;
    }

    public void Cancel()
    {
        lock (_gate)
        {
            _cts?.Cancel();
        }
    }

    /// <summary>Current state for the SSE stream and polling clients.</summary>
    public Dtos.ProgressDto GetSnapshot()
    {
        lock (_gate)
        {
            var p = _lastProgress;
            var elapsed = _stopwatch.Elapsed.TotalSeconds;
            return new Dtos.ProgressDto(
                Status: _status.ToString().ToLowerInvariant(),
                RootPath: _rootPath,
                Files: p?.Files ?? 0,
                Bytes: p?.Bytes ?? 0,
                DirectoriesDiscovered: p?.DirectoriesDiscovered ?? 0,
                DirectoriesPending: p?.DirectoriesPending ?? 0,
                Errors: p?.Errors ?? 0,
                CurrentDirectory: _status == ScanStatus.Running ? p?.CurrentDirectory : null,
                ElapsedSeconds: elapsed,
                FilesPerSecond: _estimate.FilesPerSecond,
                BytesPerSecond: _estimate.BytesPerSecond,
                EtaSeconds: _estimate.RoughEta is { } eta ? eta.TotalSeconds : null);
        }
    }

    public Dtos.ScanSummaryDto? GetSummary()
    {
        lock (_gate)
        {
            return _summary;
        }
    }

    private void Run(string path, CancellationToken cancellationToken)
    {
        ScanResult result;
        try
        {
            var progress = new Progress<ScanProgress>(OnProgress);
            result = runner(path, progress, cancellationToken);
        }
        catch (Exception ex)
        {
            // The scanner itself never throws by contract; keep the API alive regardless.
            lock (_gate)
            {
                _status = ScanStatus.Failed;
                _summary = new Dtos.ScanSummaryDto(
                    Status: "failed",
                    RootPath: path,
                    Files: 0, Directories: 0, ReparsePoints: 0, Errors: 0, TotalBytes: 0,
                    ElapsedSeconds: _stopwatch.Elapsed.TotalSeconds,
                    ErrorMessage: ex.Message);
                _stopwatch.Reset();
            }

            return;
        }

        lock (_gate)
        {
            _result = result;
            _status = result.Cancelled ? ScanStatus.Cancelled : ScanStatus.Completed;
            _summary = new Dtos.ScanSummaryDto(
                Status: result.Cancelled ? "cancelled" : "completed",
                RootPath: path,
                Files: result.Statistics.Files,
                Directories: result.Statistics.Directories,
                ReparsePoints: result.Statistics.ReparsePoints,
                Errors: result.Statistics.Errors,
                TotalBytes: result.Root.TotalSize,
                ElapsedSeconds: _stopwatch.Elapsed.TotalSeconds,
                ErrorMessage: null);
            _stopwatch.Reset();
        }
    }

    private void OnProgress(ScanProgress progress)
    {
        lock (_gate)
        {
            _lastProgress = progress;
            _estimate = _estimator.Update(new ScanSample(
                progress.Files,
                progress.Bytes,
                progress.DirectoriesDiscovered,
                progress.DirectoriesPending,
                progress.Errors,
                _stopwatch.Elapsed));
        }
    }
}
