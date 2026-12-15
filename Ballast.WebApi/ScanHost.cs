using System.Diagnostics;
using Ballast.Core.Scanning;

namespace Ballast.WebApi;

/// <summary>Blocking scan delegate, as the App shell uses it (Platform provides the real one).</summary>
public delegate ScanResult ScanRunner(string path, IProgress<ScanProgress> progress, CancellationToken cancellationToken);

/// <summary>
/// Executes scans into <see cref="ScanSession"/>s held by a <see cref="ScanSessionStore"/>:
/// one scan at a time, live counter snapshots per session id for the SSE stream, a terminal
/// summary, and callbacks for recent-target recording and history persistence. Read-only:
/// this class never touches the filesystem itself; all deletion/safety logic stays out of scope.
/// </summary>
public sealed class ScanHost(
    ScanRunner runner,
    Action<string>? recordRecent = null,
    Action<ScanSession>? onFinished = null)
{
    private readonly object _gate = new();
    private readonly ScanSessionStore _store = new();
    private readonly ScanProgressEstimator _estimator = new();
    private readonly Dictionary<string, LiveState> _live = [];

    private sealed class LiveState
    {
        public required Stopwatch Stopwatch;
        public required CancellationTokenSource Cts;
        public ScanProgress? LastProgress;
        public ThroughputEstimate Estimate;
    }

    public ScanSessionStore Store => _store;

    /// <summary>
    /// Slice 26 (decision 63): registers metadata-only sessions for history rows with a
    /// persisted tree, so a restart does not orphan past scans — <see cref="ScanSessionStore.ListFinished"/>
    /// offers them to the UI and the first tree access lazily loads the gzip file. Rows whose
    /// file is gone (evicted/deleted) stay metadata-only and keep the rescan prompt. Cheap to
    /// call repeatedly; existing session ids short-circuit.
    /// </summary>
    public void HydratePersisted(IReadOnlyList<HistoryEntry> history, ScanTreeStore trees)
    {
        foreach (var entry in history)
        {
            if (entry.ScanId is null || entry.TreeFile is null || _store.Get(entry.ScanId) is not null
                || !trees.Exists(entry.TreeFile))
            {
                continue;
            }

            var treeFile = entry.TreeFile;
            _store.AddPersisted(
                entry.ScanId,
                entry.Path,
                entry.StartedUtc,
                entry.Status,
                TimeSpan.FromMilliseconds(entry.DurationMs),
                entry.Files,
                entry.Folders,
                entry.Bytes,
                resultLoader: () => trees.Load(treeFile));
        }
    }

    /// <summary>Starts a scan and returns its session; null when another scan is still running
    /// (HTTP 409) or the path is blank (HTTP 400).</summary>
    public ScanSession? TryStart(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        ScanSession session;
        var live = new LiveState
        {
            Stopwatch = Stopwatch.StartNew(),
            Cts = new CancellationTokenSource(),
        };
        lock (_gate)
        {
            // Atomic with other TryStart calls: at most one active scan ever exists.
            if (_store.GetActive() is not null)
            {
                return null;
            }

            session = _store.Add(path);
            _live[session.Id] = live;
        }

        recordRecent?.Invoke(path);

        Task.Run(() => Run(session, live));
        return session;
    }

    public ScanSession? Get(string id) => _store.Get(id);

    /// <summary>Cancels the named session; false when it is unknown or not running.</summary>
    public bool Cancel(string id)
    {
        lock (_gate)
        {
            var session = _store.Get(id);
            if (session is null || !session.IsRunning || !_live.ContainsKey(id))
            {
                return false;
            }

            _live[id].Cts.Cancel();
            return true;
        }
    }

    /// <summary>Current state of one session for the SSE stream and polling clients.</summary>
    public Dtos.ProgressDto GetSnapshot(string id)
    {
        var session = _store.Get(id);
        if (session is null)
        {
            // Unreachable via the endpoints (they 404 first); kept as a safe fallback.
            return new Dtos.ProgressDto("unknown", null, 0, 0, 0, 0, 0, null, 0, null, null, null);
        }

        lock (_gate)
        {
            var live = _live.TryGetValue(id, out var l) ? l : null;
            var p = live?.LastProgress;
            var elapsed = live?.Stopwatch.Elapsed.TotalSeconds ?? session.Duration.TotalSeconds;
            return new Dtos.ProgressDto(
                Status: session.Status.ToString().ToLowerInvariant(),
                RootPath: session.Target,
                Files: session.IsRunning ? p?.Files ?? 0 : session.Files,
                Bytes: session.IsRunning ? p?.Bytes ?? 0 : session.Bytes,
                DirectoriesDiscovered: session.IsRunning ? p?.DirectoriesDiscovered ?? 0 : session.Folders,
                DirectoriesPending: session.IsRunning ? p?.DirectoriesPending ?? 0 : 0,
                Errors: session.IsRunning ? p?.Errors ?? 0 : 0,
                CurrentDirectory: session.IsRunning ? p?.CurrentDirectory : null,
                ElapsedSeconds: elapsed,
                FilesPerSecond: live?.Estimate.FilesPerSecond,
                BytesPerSecond: live?.Estimate.BytesPerSecond,
                EtaSeconds: live?.Estimate.RoughEta is { } eta ? eta.TotalSeconds : null);
        }
    }

    /// <summary>Terminal summary of one session, or null while running/unknown.</summary>
    public Dtos.ScanSummaryDto? GetSummary(string id)
    {
        var session = _store.Get(id);
        if (session is null || session.IsRunning)
        {
            return null;
        }

        var stats = session.Result?.Statistics;
        return new Dtos.ScanSummaryDto(
            Status: session.Status.ToString().ToLowerInvariant(),
            RootPath: session.Target,
            Files: session.Files,
            Directories: session.Folders,
            ReparsePoints: stats?.ReparsePoints ?? 0,
            Errors: stats?.Errors ?? 0,
            TotalBytes: session.Bytes,
            ElapsedSeconds: session.Duration.TotalSeconds,
            ErrorMessage: session.ErrorMessage);
    }

    private void Run(ScanSession session, LiveState live)
    {
        ScanResult result;
        try
        {
            var progress = new Progress<ScanProgress>(p => OnProgress(session.Id, p));
            result = runner(session.Target, progress, live.Cts.Token);
        }
        catch (Exception ex)
        {
            // The scanner itself never throws by contract; keep the API alive regardless.
            Finish(session, live, ScanStatus.Failed, result: null, errorMessage: ex.Message);
            return;
        }

        var status = result.Cancelled ? ScanStatus.Cancelled : ScanStatus.Completed;
        Finish(session, live, status, result, errorMessage: null);
    }

    private void Finish(ScanSession session, LiveState live, ScanStatus status, ScanResult? result, string? errorMessage)
    {
        var stats = result?.Statistics;
        TimeSpan duration;
        lock (_gate)
        {
            duration = live.Stopwatch.Elapsed;
            live.Stopwatch.Stop();
            _live.Remove(session.Id);
        }

        _store.Finish(
            session,
            status,
            duration,
            files: stats?.Files ?? 0,
            folders: stats?.Directories ?? 0,
            bytes: result?.Root.TotalSize ?? 0,
            result: status == ScanStatus.Failed ? null : result,
            errorMessage: errorMessage);

        onFinished?.Invoke(session);
    }

    private void OnProgress(string id, ScanProgress progress)
    {
        lock (_gate)
        {
            if (!_live.TryGetValue(id, out var live))
            {
                return;
            }

            live.LastProgress = progress;
            live.Estimate = _estimator.Update(new ScanSample(
                progress.Files,
                progress.Bytes,
                progress.DirectoriesDiscovered,
                progress.DirectoriesPending,
                progress.Errors,
                live.Stopwatch.Elapsed));
        }
    }
}
