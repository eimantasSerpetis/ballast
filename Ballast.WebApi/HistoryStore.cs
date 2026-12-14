using System.Text.Json;

namespace Ballast.WebApi;

/// <summary>One persisted scan-history row (decision 58): metadata only, never the tree.</summary>
public sealed record HistoryEntry(
    string Path,
    DateTimeOffset StartedUtc,
    long DurationMs,
    string Status,
    long Files,
    long Folders,
    long Bytes);

/// <summary>
/// Persists scan metadata to an app-provided path (production:
/// %LOCALAPPDATA%\Ballast\history.json). Newest first, capped at <see cref="MaxEntries"/>.
/// Missing or corrupt files degrade to an empty history; persistence errors are swallowed —
/// history must never break a scan. Like the other app-data stores, it owns its small file
/// and is tested against real temp files.
/// </summary>
public sealed class HistoryStore(string filePath)
{
    public const int MaxEntries = 100;

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public string FilePath { get; } = filePath;

    /// <summary>Loads the history, newest first; empty when the file is missing or unreadable.</summary>
    public IReadOnlyList<HistoryEntry> Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return [];
            }

            using var stream = File.OpenRead(FilePath);
            var entries = JsonSerializer.Deserialize<List<HistoryEntry>>(stream, SerializerOptions);
            return entries ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    /// <summary>Inserts an entry at the front and trims to the cap.</summary>
    public void Append(HistoryEntry entry)
    {
        try
        {
            var entries = new List<HistoryEntry>(Load());
            entries.Insert(0, entry);
            if (entries.Count > MaxEntries)
            {
                entries.RemoveRange(MaxEntries, entries.Count - MaxEntries);
            }

            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var stream = File.Create(FilePath);
            JsonSerializer.Serialize(stream, entries, SerializerOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // persistence must never break a scan
        }
    }
}
