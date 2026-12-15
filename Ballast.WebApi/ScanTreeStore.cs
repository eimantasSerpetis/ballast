using System.IO.Compression;
using System.Text.Json;
using Ballast.Core.Reporting;
using Ballast.Core.Scanning;

namespace Ballast.WebApi;

/// <summary>
/// Persists full scan trees as gzip JSON reports (slice 26, decision 63): one
/// <see cref="ScanReport"/> per finished scan, written to <c>%LOCALAPPDATA%\Ballast\scans\</c>
/// and named by scan id. Retention is enforced by callers via <see cref="Retain"/> (the
/// newest-first history order decides what survives); oversized trees (compressed bytes above
/// <see cref="MaxTreeBytes"/>) are never persisted at all — their history rows carry
/// <c>TreeFile: null</c> and keep offering rescan instead of reopen. Like HistoryStore, all
/// persistence errors are swallowed and degrade to "no persisted tree"; a scan must never
/// break because its tree could not be saved.
/// </summary>
public sealed class ScanTreeStore
{
    /// <summary>Trees retained on disk (decision 63: default 5).</summary>
    public const int MaxTrees = 5;

    /// <summary>Compressed per-tree cap: trees whose gzip report exceeds this are not persisted.</summary>
    public const long MaxTreeBytes = 64L * 1024 * 1024;

    private readonly string _directory;
    private readonly long _maxTreeBytes;

    public ScanTreeStore(string directory, long maxTreeBytes = MaxTreeBytes)
    {
        _directory = directory;
        _maxTreeBytes = maxTreeBytes;
        System.IO.Directory.CreateDirectory(directory);
    }

    /// <summary>Directory the trees are stored in.</summary>
    public string StoreDirectory => _directory;

    /// <summary>Path of a persisted tree file, without existence check.</summary>
    public string PathOf(string treeFile) => System.IO.Path.Combine(_directory, treeFile);

    /// <summary>Whether the named tree file exists (persisted rows whose file vanished report no tree).</summary>
    public bool Exists(string? treeFile) =>
        treeFile is not null && File.Exists(PathOf(treeFile));

    /// <summary>
    /// Serializes <paramref name="result"/> as a gzip ScanReport named after the scan id.
    /// Returns the file name (the history row's <c>TreeFile</c>), or null when the tree is
    /// oversized, the scan has no root, or persistence failed.
    /// </summary>
    public string? Save(string scanId, ScanResult result)
    {
        if (string.IsNullOrWhiteSpace(scanId) || result.Root is null)
        {
            return null;
        }

        var treeFile = $"{scanId}.json.gz";
        try
        {
            var report = ScanReport.FromResult(result, result.Root.FullPath, DateTimeOffset.UtcNow);
            var path = PathOf(treeFile);
            var temp = $"{path}.tmp";
            using (var stream = File.Create(temp))
            using (var gzip = new GZipStream(stream, CompressionLevel.SmallestSize))
            {
                report.Save(gzip);
            }

            if (new FileInfo(temp).Length > _maxTreeBytes)
            {
                File.Delete(temp);
                return null;
            }

            File.Move(temp, path, overwrite: true);
            return treeFile;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Loads a persisted tree back into a <see cref="ScanResult"/>; null when missing,
    /// truncated or corrupt — reopen then falls back to the rescan prompt.</summary>
    public ScanResult? Load(string? treeFile)
    {
        if (treeFile is null)
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(PathOf(treeFile));
            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            var report = ScanReport.Load(gzip);
            return new ScanResult
            {
                Root = report.ToTree(),
                Errors = [],
                Statistics = report.Statistics,
                Cancelled = report.Cancelled,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or InvalidDataException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Enforces tree retention over the history, newest first (slice 26): only the newest
    /// <see cref="MaxTrees"/> rows with a <c>TreeFile</c> keep theirs; the rest are deleted
    /// from disk. Entries without a tree are skipped; eviction is silent best-effort.
    /// </summary>
    public void Retain(IReadOnlyList<HistoryEntry> historyNewestFirst)
    {
        var kept = 0;
        foreach (var entry in historyNewestFirst)
        {
            if (entry.TreeFile is null)
            {
                continue;
            }

            kept++;
            if (kept > MaxTrees)
            {
                try
                {
                    File.Delete(PathOf(entry.TreeFile));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // stale file left behind; the next Retain pass will retry
                }
            }
        }
    }
}
