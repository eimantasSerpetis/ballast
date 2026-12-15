namespace Ballast.Platform;

/// <summary>
/// App data locations (decision 13): the action log and settings live in
/// %LOCALAPPDATA%\Ballast, which is always writable even when the exe is not.
/// </summary>
public static class BallastPaths
{
    public static string Root
    {
        get
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(baseDir, "Ballast");
        }
    }

    public static string ActionLogPath => Path.Combine(Root, "actions.jsonl");

    public static string SettingsPath => Path.Combine(Root, "settings.json");

    /// <summary>Scan-history metadata file (decision 58): path, timestamps, counters — never trees.</summary>
    public static string HistoryPath => Path.Combine(Root, "history.json");

    /// <summary>Cross-scan cleanup queue (slice 23): queued paths + metadata — never trees.</summary>
    public static string QueuePath => Path.Combine(Root, "queue.json");

    /// <summary>Persisted scan trees (slice 26, decision 63): one gzip JSON report per scan,
    /// named by scan id. Metadata and trees together cap reopen storage (see ScanTreeStore).</summary>
    public static string ScansDir => Path.Combine(Root, "scans");
}
