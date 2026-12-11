using System.Runtime.Versioning;

namespace Ballast.Platform;

/// <summary>
/// Best-effort restore of one Recycle Bin item, slice 08. The bin stores two sibling
/// files per deleted entry: <c>$R...ext</c> (the data itself) and <c>$I...ext</c> (the
/// metadata: original path, size, deletion time). The <c>$I</c> layout is v1 (legacy,
/// 260-char fixed path) and v2 (Windows 10+, 4-byte name length + name). This reader
/// validates the header strictly and <b>refuses</b> anything it cannot fully parse —
/// a wrong guess must never move data to a wrong location.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class RecycleBinFile
{
    public sealed record BinEntry(string DataPath, string MetadataPath, string OriginalPath, long OriginalSizeBytes, DateTimeOffset DeletedUtc);

    /// <summary>Parses the $I metadata sibling of <paramref name="dataFilePath"/>; null when missing/invalid.</summary>
    public static BinEntry? ReadEntry(string dataFilePath)
    {
        try
        {
            var metadataPath = MetadataPathOf(dataFilePath);
            if (!File.Exists(metadataPath) || !(File.Exists(dataFilePath) || Directory.Exists(dataFilePath)))
            {
                return null; // the $R payload is a directory for deleted folders
            }

            var bytes = File.ReadAllBytes(metadataPath);
            if (bytes.Length < 24)
            {
                return null;
            }

            var version = BitConverter.ToUInt64(bytes, 0);
            var size = (long)BitConverter.ToUInt64(bytes, 8);
            var deletedFileTime = BitConverter.ToInt64(bytes, 16);
            string originalPath;
            if (version == 2)
            {
                if (bytes.Length < 28)
                {
                    return null;
                }

                var nameLength = BitConverter.ToInt32(bytes, 24);
                if (nameLength <= 0 || 28 + nameLength * 2 > bytes.Length)
                {
                    return null;
                }

                originalPath = System.Text.Encoding.Unicode.GetString(bytes, 28, nameLength * 2);
                // Windows stores the name WITH its null terminator in the length field
                // (verified live: 92 chars for a 91-char path); trim only trailing nulls.
                originalPath = originalPath.TrimEnd('\0');
            }
            else if (version == 1)
            {
                // Fixed 260-char UTF-16 path right after the 24-byte header.
                const int pathBytes = 260 * 2;
                if (bytes.Length < 24 + pathBytes)
                {
                    return null;
                }

                originalPath = System.Text.Encoding.Unicode.GetString(bytes, 24, pathBytes).TrimEnd('\0');
            }
            else
            {
                return null; // Unknown metadata version — refuse, do not guess.
            }

            // Directory entries store the original path WITH a trailing separator
            // (verified live on Windows 11: "...\folder\"); files never do. Normalize
            // exactly one trailing separator; anything else stays a refusal.
            if (originalPath.EndsWith('\\'))
            {
                originalPath = originalPath[..^1];
                if (originalPath.EndsWith('\\'))
                {
                    return null;
                }
            }

            if (!Path.IsPathRooted(originalPath)
                || originalPath.Contains('\0'))
            {
                return null;
            }

            if (size < 0)
            {
                return null;
            }

            return new BinEntry(dataFilePath, metadataPath, originalPath, size, DateTimeOffset.FromFileTime(deletedFileTime));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Restores one entry: moves the $R data file back to the original location,
    /// recreating missing directories, then removes the $I metadata — the same steps
    /// the shell's own Restore verb performs. Best effort; every failure has a reason.
    /// </summary>
    public static (string? RestoredPath, string? Error) Restore(
        string dataFilePath,
        Func<string, bool> isProtected,
        Func<string, bool> pathExists,
        Action<string> deleteMetadata)
    {
        var entry = ReadEntry(dataFilePath);
        if (entry is null)
        {
            return (null, "Trash metadata is missing or unreadable — cannot verify the original location.");
        }

        if (isProtected(entry.OriginalPath))
        {
            return (null, "Original location is a protected path — refusing to restore.");
        }

        if (pathExists(entry.OriginalPath))
        {
            return (null, "Original location is occupied by an item with the same name.");
        }

        try
        {
            var parent = Path.GetDirectoryName(entry.OriginalPath);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            if (Directory.Exists(dataFilePath))
            {
                Directory.Move(dataFilePath, entry.OriginalPath);
            }
            else
            {
                File.Move(dataFilePath, entry.OriginalPath);
            }

            deleteMetadata(entry.MetadataPath);
            return (entry.OriginalPath, null);
        }
        catch (Exception ex)
        {
            return (null, $"Restore failed: {ex.Message}");
        }
    }

    private static string MetadataPathOf(string dataFilePath)
    {
        var directory = Path.GetDirectoryName(dataFilePath) ?? string.Empty;
        var name = Path.GetFileName(dataFilePath);
        if (name.Length > 1 && name[0] == '$' && (name[1] == 'R' || name[1] == 'r'))
        {
            // Real bin layout: "$R<stem>" → sibling "$I<stem>".
            name = "$I" + name[2..];
        }
        else if (name.Length > 0 && (name[0] == 'R' || name[0] == 'r'))
        {
            // Tolerate callers that pass the stem without the '$' prefix.
            name = "I" + name[1..];
        }

        return Path.Combine(directory, name);
    }
}
