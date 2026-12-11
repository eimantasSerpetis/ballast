using System.Globalization;
using Ballast.Core.Formatting;
using Ballast.Core.Rules;

namespace Ballast.Core.Cleanup;

/// <summary>
/// One queued cleanup item: a matched file or folder subtree, still carrying the rule
/// and risk of the suggestion it came from. Consumed by the review screen and the
/// deletion executor (slice 08).
/// </summary>
public sealed record CleanupEntry(
    string FullPath,
    bool IsDirectory,
    long Bytes,
    string RuleId,
    string RuleDescription,
    SuggestionRisk Risk,
    DateTimeOffset ModifiedUtc = default);

/// <summary>Aggregated queue totals with a per-risk breakdown (review-screen requirement).</summary>
public sealed record CleanupTotals(
    int TotalCount,
    long TotalBytes,
    int SafeCount,
    long SafeBytes,
    int ReviewCount,
    long ReviewBytes,
    int RiskyCount,
    long RiskyBytes)
{
    public static CleanupTotals Compute(IReadOnlyList<CleanupEntry> entries)
    {
        int safe = 0, review = 0, risky = 0;
        long safeBytes = 0, reviewBytes = 0, riskyBytes = 0;
        foreach (var entry in entries)
        {
            switch (entry.Risk)
            {
                case SuggestionRisk.Safe:
                    safe++;
                    safeBytes += entry.Bytes;
                    break;
                case SuggestionRisk.Review:
                    review++;
                    reviewBytes += entry.Bytes;
                    break;
                default:
                    risky++;
                    riskyBytes += entry.Bytes;
                    break;
            }
        }

        return new CleanupTotals(
            entries.Count,
            safeBytes + reviewBytes + riskyBytes,
            safe, safeBytes,
            review, reviewBytes,
            risky, riskyBytes);
    }

    /// <summary>"N items, X total — safe: n (x), review: n (x), risky: n (x)".</summary>
    public string BreakdownText
    {
        get
        {
            var count = $"{TotalCount.ToString("N0", CultureInfo.InvariantCulture)} items, {DisplayFormat.FormatSize(TotalBytes)}";
            var parts = new List<string>(3);
            if (SafeCount > 0)
            {
                parts.Add($"safe: {SafeCount.ToString("N0", CultureInfo.InvariantCulture)} ({DisplayFormat.FormatSize(SafeBytes)})");
            }

            if (ReviewCount > 0)
            {
                parts.Add($"review: {ReviewCount.ToString("N0", CultureInfo.InvariantCulture)} ({DisplayFormat.FormatSize(ReviewBytes)})");
            }

            if (RiskyCount > 0)
            {
                parts.Add($"risky: {RiskyCount.ToString("N0", CultureInfo.InvariantCulture)} ({DisplayFormat.FormatSize(RiskyBytes)})");
            }

            return parts.Count == 0 ? count : $"{count} — {string.Join(", ", parts)}";
        }
    }
}

/// <summary>
/// Builds the deduplicated queue. Overlapping rules must not delete the same path twice
/// (slice 07 known issue): identical paths collapse, and any entry fully contained in an
/// accepted folder entry is dropped — deleting the folder already removes it.
/// </summary>
public static class CleanupQueueBuilder
{
    public static IReadOnlyList<CleanupEntry> Build(IEnumerable<CleanupEntry> entries)
    {
        // Materialize once: the dedupe pass below re-enumerates the source, and a lazy
        // caller projection (e.g. Suggestions → queue hand-off) would then produce new
        // record instances that the reference-based final filter silently drops.
        var source = entries.ToList();
        var caseInsensitive = OperatingSystem.IsWindows();

        // Folders first, then shorter paths, so an outer folder is accepted before its contents.
        var ordered = source
            .OrderByDescending(e => e.IsDirectory)
            .ThenBy(e => e.FullPath.Length)
            .ThenBy(e => e.FullPath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var seen = new HashSet<string>(Compare(caseInsensitive));
        var acceptedFolders = new List<string>();
        var result = new List<CleanupEntry>();
        foreach (var entry in ordered)
        {
            var path = entry.FullPath;
            if (!seen.Add(path))
            {
                continue; // same path proposed by an overlapping rule
            }

            if (acceptedFolders.Any(folder => IsContained(path, folder, caseInsensitive)))
            {
                continue; // inside an already-accepted folder subtree
            }

            if (entry.IsDirectory)
            {
                acceptedFolders.Add(path);
            }

            result.Add(entry);
        }

        // Preserve the caller's original order for stable display.
        var kept = new HashSet<CleanupEntry>(result, ReferenceEqualityComparer.Instance);
        return [.. source.Where(kept.Contains)];
    }

    private static StringComparer Compare(bool caseInsensitive) =>
        caseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static bool IsContained(string path, string folder, bool caseInsensitive)
    {
        var comparison = caseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return path.Length > folder.Length
            && path.StartsWith(folder, comparison)
            && (folder.Length == 0 || path[folder.Length] == '\\' || path[folder.Length] == '/');
    }
}
