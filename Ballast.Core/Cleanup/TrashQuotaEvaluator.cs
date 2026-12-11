using Ballast.Core.Platform;

namespace Ballast.Core.Cleanup;

/// <summary>Volume-root helper shared by the quota evaluator and its callers.</summary>
public static class TrashVolume
{
    /// <summary>
    /// The volume root containing <paramref name="path"/> (e.g. "C:\"), or empty when it
    /// cannot be determined. Pure path arithmetic — no disk access.
    /// </summary>
    public static string RootOf(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path)) ?? string.Empty;
            // Normalize: Path.GetPathRoot returns UNC roots ("\\server\share") without a
            // trailing separator while drive roots have one; callers compare roots, so
            // always end with a separator.
            return root.Length > 0 && root[^1] is not '\\' and not '/' ? root + '\\' : root;
        }
        catch
        {
            return string.Empty;
        }
    }
}

/// <summary>One entry's verdict after the recycle-bin quota pre-check (deletion pipeline step 3).</summary>
/// <param name="Entry">The queued entry.</param>
/// <param name="Permanent">
/// True when the entry demonstrably does not fit into the volume's trash: it will be
/// permanently deleted and therefore needs its own explicit confirmation section.
/// </param>
/// <param name="Reason">Human-readable why, for the permanent section.</param>
public sealed record OversizeVerdict(CleanupEntry Entry, bool Permanent, string? Reason)
{
    public static string ReasonFor(long bytes, long remainingBytes, string volumeRoot) =>
        $"Item is larger than the remaining recycle-bin capacity on {volumeRoot} " +
        $"({remainingBytes:N0} bytes free); the shell would permanently delete it.";
}

/// <summary>
/// Recycle-bin quota pre-check, pure and injectable (tests use fake quotas):
/// an entry is flagged permanent when its size exceeds the trash space still
/// available on its volume, accounting for larger entries already planned for the
/// same volume. Entries on volumes with unknown quota stay in the normal trash
/// section — the OS reports the real outcome per item and nothing is destroyed silently.
/// </summary>
public static class TrashQuotaEvaluator
{
    public static IReadOnlyList<OversizeVerdict> Evaluate(
        IReadOnlyList<CleanupEntry> entries,
        Func<string, TrashQuota?> quotaForVolume)
    {
        var verdicts = new List<OversizeVerdict>(entries.Count);
        var pendingPerVolume = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        // Largest first so the pending reservation is consumed in descending order.
        foreach (var entry in entries.OrderByDescending(e => e.Bytes))
        {
            var volumeRoot = TrashVolume.RootOf(entry.FullPath);
            var quota = quotaForVolume(volumeRoot);
            if (quota is null || volumeRoot.Length == 0)
            {
                verdicts.Add(new OversizeVerdict(entry, Permanent: false, null));
                continue;
            }

            pendingPerVolume.TryGetValue(volumeRoot, out var pending);
            var remaining = quota.CapacityBytes - quota.UsedBytes - pending;
            if (entry.Bytes > remaining)
            {
                verdicts.Add(new OversizeVerdict(
                    entry, Permanent: true, OversizeVerdict.ReasonFor(entry.Bytes, remaining, volumeRoot)));
            }
            else
            {
                pendingPerVolume[volumeRoot] = pending + entry.Bytes;
                verdicts.Add(new OversizeVerdict(entry, Permanent: false, null));
            }
        }

        return [.. verdicts];
    }
}
