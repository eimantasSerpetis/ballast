using Ballast.Core.Scanning;

namespace Ballast.WebApi;

public enum ScanStatus
{
    Running,
    Completed,
    Cancelled,
    Failed,
}

/// <summary>
/// One addressable scan: created at start, terminal afterwards. The in-memory
/// <see cref="Result"/> tree is retained only for the newest few completed sessions
/// (retention lives in <see cref="ScanSessionStore"/>); metadata stays for the host lifetime.
/// Slice 26 (decision 63): sessions hydrated from persisted scan history get a
/// <see cref="ResultLoader"/> instead of a tree — the tree loads lazily on first access so a
/// reopen never pays for a scan the user did not open, and an in-memory eviction falls back
/// to the loader (the tree can re-hydrate from disk).
/// </summary>
public sealed class ScanSession
{
    private readonly object _resultGate = new();
    private ScanResult? _result;
    private bool _resultLoaded;

    public required string Id { get; init; }
    public required string Target { get; init; }
    public DateTimeOffset StartedUtc { get; init; }
    public ScanStatus Status { get; internal set; }
    public TimeSpan Duration { get; internal set; }
    public long Files { get; internal set; }
    public long Folders { get; internal set; }
    public long Bytes { get; internal set; }

    /// <summary>
    /// Tree of the finished scan; null while running, once evicted by retention, or when the
    /// lazy load has not happened yet. Accessing it hydrates a persisted tree exactly once
    /// (failures are cached — a corrupt file is not re-read on every request).
    /// </summary>
    public ScanResult? Result
    {
        get
        {
            lock (_resultGate)
            {
                if (!_resultLoaded && ResultLoader is { } loader)
                {
                    _result = loader();
                    _resultLoaded = true;
                }

                return _result;
            }
        }
        internal set
        {
            lock (_resultGate)
            {
                _result = value;
                _resultLoaded = value is not null || ResultLoader is null;
            }
        }
    }

    /// <summary>Lazy tree source for history-backed sessions; stays set after a load so an
    /// eviction can drop back to the loader. Null for live scans.</summary>
    public Func<ScanResult?>? ResultLoader { get; init; }

    /// <summary>Whether this session has (or can lazily load) a tree — the /api/sessions
    /// "reopen" flag. Deliberately does not trigger the lazy load.</summary>
    public bool HasTree
    {
        get
        {
            lock (_resultGate)
            {
                return _resultLoaded ? _result is not null : ResultLoader is not null;
            }
        }
    }

    /// <summary>Set only for failed scans (the runner's exception message).</summary>
    public string? ErrorMessage { get; internal set; }

    public bool IsRunning => Status == ScanStatus.Running;

    /// <summary>Drops the in-memory tree (retention); loader-backed sessions can re-hydrate.</summary>
    internal void EvictResult()
    {
        lock (_resultGate)
        {
            _result = null;
            _resultLoaded = false;
        }
    }
}

/// <summary>
/// Thread-safe session registry: one scan at a time (second start refused → HTTP 409) and
/// the last <see cref="MaxRetainedTrees"/> completed trees retained in memory, oldest evicted
/// (a large scan is tens of MB; metadata records are tiny and all kept for the host lifetime).
/// Slice 26 (decision 63): history-backed sessions can be registered with a lazy tree loader
/// (<see cref="AddPersisted"/>); their trees count against the same retention cap, and an
/// eviction falls back to the loader instead of losing the tree for good.
/// </summary>
public sealed class ScanSessionStore
{
    public const int MaxRetainedTrees = 3;

    private readonly object _gate = new();
    private readonly List<ScanSession> _sessions = [];

    /// <summary>Registers a new running session; callers must ensure no other scan is active.</summary>
    public ScanSession Add(string target)
    {
        var session = new ScanSession
        {
            Id = NewId(),
            Target = target,
            StartedUtc = DateTimeOffset.UtcNow,
            Status = ScanStatus.Running,
        };

        lock (_gate)
        {
            _sessions.Add(session);
        }

        return session;
    }

    /// <summary>
    /// Registers a finished, history-backed session (slice 26) with a lazy tree loader.
    /// Inserted before all live sessions: it is older than anything started in this host
    /// lifetime, and <see cref="ListFinished"/> returns newest first — the UI must prefer
    /// the live session when both exist for a path. Unknown ids are ignored (duplicate id
    /// means the session is already registered).
    /// </summary>
    public void AddPersisted(
        string id,
        string target,
        DateTimeOffset startedUtc,
        string status,
        TimeSpan duration,
        long files,
        long folders,
        long bytes,
        Func<ScanResult?> resultLoader)
    {
        var session = new ScanSession
        {
            Id = id,
            Target = target,
            StartedUtc = startedUtc,
            Status = status == "cancelled" ? ScanStatus.Cancelled : ScanStatus.Completed,
            Duration = duration,
            Files = files,
            Folders = folders,
            Bytes = bytes,
            ResultLoader = resultLoader,
        };

        lock (_gate)
        {
            if (_sessions.Any(s => string.Equals(s.Id, session.Id, StringComparison.Ordinal)))
            {
                return;
            }

            _sessions.Insert(0, session);
        }
    }

    public ScanSession? Get(string id)
    {
        lock (_gate)
        {
            return _sessions.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));
        }
    }

    /// <summary>All terminal sessions, newest first (the UI matches history rows against
    /// these to offer "reopen retained results" vs. "rescan").</summary>
    public IReadOnlyList<ScanSession> ListFinished()
    {
        lock (_gate)
        {
            var finished = _sessions.Where(s => !s.IsRunning).ToList();
            finished.Reverse();
            return finished;
        }
    }

    /// <summary>The currently running session, or null.</summary>
    public ScanSession? GetActive()
    {
        lock (_gate)
        {
            return _sessions.LastOrDefault(s => s.IsRunning);
        }
    }

    /// <summary>
    /// Marks a session terminal, records its summary numbers, and applies tree retention.
    /// </summary>
    public void Finish(
        ScanSession session,
        ScanStatus status,
        TimeSpan duration,
        long files,
        long folders,
        long bytes,
        ScanResult? result,
        string? errorMessage = null)
    {
        lock (_gate)
        {
            session.Status = status;
            session.Duration = duration;
            session.Files = files;
            session.Folders = folders;
            session.Bytes = bytes;
            session.Result = result;
            session.ErrorMessage = errorMessage;
            ApplyRetention();
        }
    }

    private void ApplyRetention()
    {
        var retained = 0;
        // Oldest first: drop trees beyond the retention cap. Cancelled/failed sessions carry
        // no tree and never count. Evicting a loader-backed session falls back to its lazy
        // load (the persisted file can re-hydrate it on demand).
        for (var i = _sessions.Count - 1; i >= 0; i--)
        {
            var session = _sessions[i];
            if (!session.HasTree)
            {
                continue;
            }

            retained++;
            if (retained > MaxRetainedTrees)
            {
                session.EvictResult();
            }
        }
    }

    private static string NewId() => Guid.NewGuid().ToString("N")[..12];
}
