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
/// </summary>
public sealed class ScanSession
{
    public required string Id { get; init; }
    public required string Target { get; init; }
    public DateTimeOffset StartedUtc { get; init; }
    public ScanStatus Status { get; internal set; }
    public TimeSpan Duration { get; internal set; }
    public long Files { get; internal set; }
    public long Folders { get; internal set; }
    public long Bytes { get; internal set; }
    public long Errors { get; internal set; }

    /// <summary>Tree of the finished scan; null while running or once evicted by retention.</summary>
    public ScanResult? Result { get; internal set; }

    /// <summary>Set only for failed scans (the runner's exception message).</summary>
    public string? ErrorMessage { get; internal set; }

    public bool IsRunning => Status == ScanStatus.Running;
}

/// <summary>
/// Thread-safe session registry: one scan at a time (second start refused → HTTP 409) and
/// the last <see cref="MaxRetainedTrees"/> completed trees retained in memory, oldest evicted
/// (a large scan is tens of MB; metadata records are tiny and all kept for the host lifetime).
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
        string? errorMessage = null,
        long errors = 0)
    {
        lock (_gate)
        {
            session.Status = status;
            session.Duration = duration;
            session.Files = files;
            session.Folders = folders;
            session.Bytes = bytes;
            session.Errors = errors;
            session.Result = result;
            session.ErrorMessage = errorMessage;
            ApplyRetention();
        }
    }

    private void ApplyRetention()
    {
        var retained = 0;
        // Oldest first: drop trees beyond the retention cap. Cancelled/failed sessions carry
        // no tree and never count.
        for (var i = _sessions.Count - 1; i >= 0; i--)
        {
            if (_sessions[i].Result is null)
            {
                continue;
            }

            retained++;
            if (retained > MaxRetainedTrees)
            {
                _sessions[i].Result = null;
            }
        }
    }

    private static string NewId() => Guid.NewGuid().ToString("N")[..12];
}
