using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ballast.Core.Cleanup;

/// <summary>
/// One line of the local action log (PROJECT_BRIEF §6): every deletion attempt —
/// success or failure — is recorded. <see cref="Method"/> is "trash" (restorable),
/// "permanent" (never restorable) or "restore" (an undo of a trash entry).
/// </summary>
public sealed record ActionLogEntry(
    DateTimeOffset TimestampUtc,
    string FullPath,
    bool IsDirectory,
    long Bytes,
    DateTimeOffset ModifiedUtc,
    string Method,
    string? TrashDestination,
    bool Success,
    string? Error)
{
    public const string TrashMethod = "trash";
    public const string PermanentMethod = "permanent";
    public const string RestoreMethod = "restore";

    /// <summary>True when an undo attempt may restore this entry from the trash.</summary>
    public bool IsRestorable =>
        Success
        && string.Equals(Method, TrashMethod, StringComparison.Ordinal)
        && !string.IsNullOrEmpty(TrashDestination);
}

/// <summary>
/// JSONL writer/reader for the action log at an app-provided path (normally
/// %LOCALAPPDATA%\Ballast\actions.jsonl, decision 13). Append failures never break
/// the delete chain — they are swallowed so a logging hiccup cannot leave half a batch.
/// </summary>
public sealed class ActionLog(string filePath)
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string FilePath { get; } = filePath;

    public void Append(ActionLogEntry entry)
    {
        try
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(FilePath, JsonSerializer.Serialize(entry, SerializerOptions) + Environment.NewLine);
        }
        catch
        {
            // Never let the log break the deletion chain.
        }
    }

    /// <summary>Reads all entries; corrupt lines are skipped (best-effort audit trail).</summary>
    public IReadOnlyList<ActionLogEntry> Read()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return [];
            }

            var entries = new List<ActionLogEntry>();
            foreach (var line in File.ReadLines(FilePath))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    var entry = JsonSerializer.Deserialize<ActionLogEntry>(line, SerializerOptions);
                    if (entry is not null)
                    {
                        entries.Add(entry);
                    }
                }
                catch (JsonException)
                {
                    // Skip a torn or corrupt line; the rest of the log stays usable.
                }
            }

            return entries;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Timestamp formatted for log display (local time).</summary>
    public static string FormatTimestamp(DateTimeOffset timestampUtc) =>
        timestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}
