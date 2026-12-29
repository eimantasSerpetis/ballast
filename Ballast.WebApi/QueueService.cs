using System.Text.Json;
using Ballast.Core.FileSystem;
using Ballast.Core.Platform;

namespace Ballast.WebApi;

/// <summary>
/// One queued cleanup item (slice 23): a file or folder the user queued for later
/// deletion, carrying its risk level and source scan at add time. Persisted dumb —
/// never a reference to a scan tree (trees get evicted), never recomputed later.
/// </summary>
public sealed record QueueEntry(
    string Path,
    bool IsDirectory,
    long Bytes,
    string Risk,
    string SourceScanId,
    DateTimeOffset AddedUtc);

/// <summary>
/// Cross-scan cleanup queue (decision 58): server-side over Core's risk model,
/// persisted to an app-provided file (production: %LOCALAPPDATA%\Ballast\queue.json).
/// Dedupes by path case-insensitively; protected paths never enter the queue.
/// Existence re-verification happens at <see cref="List"/> time as an advisory flag —
/// missing entries stay queued. All mutations happen under a lock; the file is the
/// only state, so a restart keeps the queue. Persistence is best-effort like the
/// other app-data stores: errors are swallowed, corrupt files degrade to empty.
/// </summary>
public sealed class QueueService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly string _filePath;
    private readonly IFileSystem _fileSystem;
    private readonly IReadOnlyList<string> _protectedPaths;
    private readonly object _lock = new();

    public QueueService(string filePath, IFileSystem fileSystem, IReadOnlyList<string> protectedPaths)
    {
        _filePath = filePath;
        _fileSystem = fileSystem;
        _protectedPaths = protectedPaths;
    }

    /// <summary>Outcome of one add request item: added, duplicate (already queued — no-op, not an error), or protected (rejected, never queued).</summary>
    public sealed record AddOutcome(string Path, string Outcome, string? Reason = null);

    /// <summary>The full queue with a per-entry missing flag (advisory; re-verified against the filesystem).</summary>
    public (int Count, IReadOnlyList<Dtos.QueueEntryDto> Entries) List()
    {
        lock (_lock)
        {
            var entries = Load();
            return (entries.Count, entries
                .Select(e => ToDto(e, missing: !Exists(e)))
                .ToList());
        }
    }

    /// <summary>Raw entries + per-entry missing flag, for the slice-24 delete chain (same re-verification as <see cref="List"/>).</summary>
    public IReadOnlyList<(QueueEntry Entry, bool Missing)> ListWithFlags()
    {
        lock (_lock)
        {
            var entries = Load();
            return [.. entries.Select(e => (e, !Exists(e)))];
        }
    }

    /// <summary>
    /// Adds items in request order. Dedupe is by path (case-insensitive): re-adding an
    /// existing path is a no-op reported as "duplicate". Protected paths are rejected
    /// with a reason — they never enter the queue (Brief §6).
    /// </summary>
    public IReadOnlyList<AddOutcome> Add(IReadOnlyList<Dtos.QueueItemDto>? items)
    {
        if (items is null || items.Count == 0)
        {
            return [];
        }

        lock (_lock)
        {
            var entries = Load();
            var queued = new HashSet<string>(entries.Select(e => e.Path), StringComparer.OrdinalIgnoreCase);
            var outcomes = new List<AddOutcome>(items.Count);

            foreach (var item in items)
            {
                if (item is null || string.IsNullOrWhiteSpace(item.Path))
                {
                    outcomes.Add(new AddOutcome(item?.Path ?? string.Empty, "invalid", "path is required"));
                    continue;
                }

                if (ProtectedPathCheck.IsProtected(item.Path, _protectedPaths))
                {
                    outcomes.Add(new AddOutcome(item.Path, "protected", "protected system path — never queued"));
                    continue;
                }

                if (!queued.Add(item.Path))
                {
                    outcomes.Add(new AddOutcome(item.Path, "duplicate", "already queued"));
                    continue;
                }

                entries.Add(new QueueEntry(
                    item.Path,
                    item.IsDirectory,
                    item.Bytes,
                    item.Risk is "safe" or "review" or "risky" ? item.Risk : "review",
                    item.SourceScanId ?? string.Empty,
                    DateTimeOffset.UtcNow));
                outcomes.Add(new AddOutcome(item.Path, "added"));
            }

            Save(entries);
            return outcomes;
        }
    }

    /// <summary>Removes the given paths (case-insensitive match); returns how many entries were removed.</summary>
    public int Remove(IEnumerable<string>? paths)
    {
        if (paths is null)
        {
            return 0;
        }

        var toRemove = paths
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (toRemove.Count == 0)
        {
            return 0;
        }

        lock (_lock)
        {
            var entries = Load();
            var kept = entries.Where(e => !toRemove.Contains(e.Path)).ToList();
            var removed = entries.Count - kept.Count;
            if (removed > 0)
            {
                Save(kept);
            }

            return removed;
        }
    }

    /// <summary>Removes every entry and persists the empty queue.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            Save([]);
        }
    }

    private Dtos.QueueEntryDto ToDto(QueueEntry entry, bool missing) => new(
        entry.Path,
        entry.IsDirectory,
        entry.Bytes,
        entry.Risk,
        entry.SourceScanId,
        entry.AddedUtc,
        missing);

    private bool Exists(QueueEntry entry) =>
        entry.IsDirectory ? _fileSystem.DirectoryExists(entry.Path) : _fileSystem.FileExists(entry.Path);

    private List<QueueEntry> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return [];
            }

            using var stream = File.OpenRead(_filePath);
            var entries = JsonSerializer.Deserialize<List<QueueEntry?>>(stream, SerializerOptions);
            // Corrupt/partial rows (null elements, blank paths) are dropped rather than
            // allowed to poison every later list/add operation.
            return entries is null
                ? []
                : [.. entries.Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Path)).Select(e => e!)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Save(List<QueueEntry> entries)
    {
        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var stream = File.Create(_filePath);
            JsonSerializer.Serialize(stream, entries, SerializerOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // persistence must never break the queue
        }
    }
}