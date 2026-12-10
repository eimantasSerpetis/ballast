namespace Ballast.Core.Scanning;

/// <summary>Cumulative scan counters as of a moment during a scan.</summary>
/// <param name="Files">Files seen so far.</param>
/// <param name="Bytes">Bytes of files seen so far.</param>
/// <param name="DirectoriesDiscovered">Child directories discovered so far (reparse points included).</param>
/// <param name="DirectoriesPending">Directories discovered but not yet enumerated (in the worker queue).</param>
/// <param name="Errors">Enumeration errors (skipped entries) so far.</param>
/// <param name="CurrentDirectory">Directory most recently processed; null on the final report.</param>
public sealed record ScanProgress(
    long Files,
    long Bytes,
    long DirectoriesDiscovered,
    long DirectoriesPending,
    long Errors,
    string? CurrentDirectory);

/// <summary>One observation of cumulative counters at a point in time, fed to <see cref="ScanProgressEstimator"/>.</summary>
public readonly record struct ScanSample(
    long Files,
    long Bytes,
    long DirectoriesDiscovered,
    long DirectoriesPending,
    long Errors,
    TimeSpan Elapsed);

/// <summary>Smoothed throughput plus a rough ETA when the estimate is meaningful.</summary>
public readonly record struct ThroughputEstimate(
    double FilesPerSecond,
    double BytesPerSecond,
    TimeSpan? RoughEta);

/// <summary>
/// Pure, incremental calculator for scan throughput and a rough ETA (decision 18: honest
/// counters, no fake percentage). A directory-queue scanner cannot know how many entries
/// remain, so the ETA is an explicit extrapolation: once throughput has stabilized, it
/// assumes the not-yet-enumerated part of the tree behaves, on average, like the part
/// already enumerated — each queued directory yields the average number of subdirectories
/// an enumerated directory yielded (a branching-process estimate). When that assumption
/// is unbounded (≈1 or more subdirectories per directory), throughput is unstable, or
/// elapsed time is still inside the warm-up period, no ETA is returned.
/// </summary>
public sealed class ScanProgressEstimator
{
    private readonly TimeSpan _warmup;
    private readonly TimeSpan _window;
    private readonly int _minSamples;
    private readonly List<ScanSample> _samples = [];

    public ScanProgressEstimator(TimeSpan? warmup = null, TimeSpan? window = null, int? minSamples = null)
    {
        _warmup = warmup ?? TimeSpan.FromSeconds(2);
        _window = window ?? TimeSpan.FromSeconds(6);
        _minSamples = Math.Max(2, minSamples ?? 4);
    }

    /// <summary>
    /// Feeds one sample (elapsed must be non-decreasing across calls) and returns the
    /// current estimate over the sliding window.
    /// </summary>
    public ThroughputEstimate Update(ScanSample sample)
    {
        _samples.Add(sample);
        var horizon = sample.Elapsed - _window;
        _samples.RemoveAll(s => s.Elapsed < horizon);

        var first = _samples[0];
        var last = _samples[^1];
        var span = last.Elapsed - first.Elapsed;

        var filesPerSecond = span > TimeSpan.Zero ? (last.Files - first.Files) / span.TotalSeconds : 0d;
        var bytesPerSecond = span > TimeSpan.Zero ? (last.Bytes - first.Bytes) / span.TotalSeconds : 0d;

        return new ThroughputEstimate(filesPerSecond, bytesPerSecond, ComputeEta(first, last));
    }

    private TimeSpan? ComputeEta(ScanSample first, ScanSample last)
    {
        if (last.Elapsed < _warmup || _samples.Count < _minSamples)
        {
            return null;
        }

        var span = last.Elapsed - first.Elapsed;
        if (span <= TimeSpan.Zero || !ThroughputStable())
        {
            return null;
        }

        // Directories fully enumerated inside the window, and children discovered by them.
        var completedDelta = (last.DirectoriesDiscovered - last.DirectoriesPending)
                           - (first.DirectoriesDiscovered - first.DirectoriesPending);
        if (completedDelta <= 0)
        {
            return null;
        }

        var discoveredDelta = last.DirectoriesDiscovered - first.DirectoriesDiscovered;
        if (discoveredDelta < 0)
        {
            return null;
        }

        // Average subdirectories yielded per enumerated directory (branching factor).
        var subdirsPerDirectory = (double)discoveredDelta / completedDelta;
        if (subdirsPerDirectory >= 0.95)
        {
            // Each directory spawns ~another directory: the extrapolation never converges.
            return null;
        }

        var dirsPerSecond = completedDelta / span.TotalSeconds;
        var remainingDirectories = last.DirectoriesPending
            + last.DirectoriesPending * subdirsPerDirectory / (1 - subdirsPerDirectory);
        var etaSeconds = remainingDirectories / dirsPerSecond;

        if (!double.IsFinite(etaSeconds) || etaSeconds < 0 || etaSeconds > TimeSpan.FromDays(1).TotalSeconds)
        {
            return null;
        }

        return TimeSpan.FromSeconds(etaSeconds);
    }

    /// <summary>
    /// Rough stability check: files/s over the first half of the window vs the second half
    /// must both be positive and within a tolerance of each other.
    /// </summary>
    private bool ThroughputStable()
    {
        var last = _samples[^1];
        var midpoint = _samples[0].Elapsed + (last.Elapsed - _samples[0].Elapsed) / 2;
        var split = _samples.FindIndex(s => s.Elapsed >= midpoint);
        if (split <= 0 || _samples.Count - split < 2)
        {
            return false;
        }

        var span1 = _samples[split - 1].Elapsed - _samples[0].Elapsed;
        var span2 = last.Elapsed - _samples[split].Elapsed;
        if (span1 <= TimeSpan.Zero || span2 <= TimeSpan.Zero)
        {
            return false;
        }

        var rate1 = (_samples[split - 1].Files - _samples[0].Files) / span1.TotalSeconds;
        var rate2 = (last.Files - _samples[split].Files) / span2.TotalSeconds;
        if (rate1 <= 0 || rate2 <= 0)
        {
            return false;
        }

        return Math.Max(rate1, rate2) / Math.Min(rate1, rate2) <= 1.35;
    }
}
