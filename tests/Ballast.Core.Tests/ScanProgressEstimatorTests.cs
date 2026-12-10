using Ballast.Core.Scanning;

namespace Ballast.Core.Tests;

public class ScanProgressEstimatorTests
{
    private static ScanSample Sample(
        double elapsedSeconds, long files, long bytes, long discovered, long pending, long errors = 0) =>
        new(files, bytes, discovered, pending, errors, TimeSpan.FromSeconds(elapsedSeconds));

    [Fact]
    public void EarlySamples_ThroughputShownButNoEta()
    {
        var estimator = new ScanProgressEstimator();
        var estimate = default(ThroughputEstimate);
        for (var t = 0.25; t <= 1.75; t += 0.25)
        {
            estimate = estimator.Update(Sample(t, files: (long)(1000 * t), bytes: 1000, discovered: 50, pending: 10));
        }

        Assert.Null(estimate.RoughEta);
        Assert.True(estimate.FilesPerSecond > 0);
    }

    [Fact]
    public void StableConstantRate_EtaAppears()
    {
        // Model: 10 dirs/s fully enumerated, each yielding 0.5 subdirs on average,
        // starting from a backlog of 100 pending directories (drains at 5/s).
        var estimator = new ScanProgressEstimator();
        var estimate = default(ThroughputEstimate);
        for (var t = 0.5; t <= 8.0; t += 0.5)
        {
            var discovered = 100 + 5.0 * t;
            var pending = Math.Max(0, discovered - 10.0 * t);
            estimate = estimator.Update(Sample(t, files: (long)(20 * t), bytes: 0, discovered: (long)discovered, pending: (long)pending));
        }

        Assert.NotNull(estimate.RoughEta);
    }

    [Fact]
    public void RunawayTreeSubdirectoryRatio_NoEta()
    {
        // Each enumerated directory yields 3 subdirs on average: the extrapolation never
        // converges, so the estimator must refuse an ETA.
        var estimator = new ScanProgressEstimator();
        var estimate = default(ThroughputEstimate);
        for (var t = 0.5; t <= 8.0; t += 0.5)
        {
            var discovered = 100 + 30.0 * t;
            estimate = estimator.Update(Sample(t, files: (long)(20 * t), bytes: 0, discovered: (long)discovered, pending: (long)(discovered - 10.0 * t)));
        }

        Assert.Null(estimate.RoughEta);
    }

    [Fact]
    public void StalledThroughput_NoEta()
    {
        var estimator = new ScanProgressEstimator();
        var estimate = default(ThroughputEstimate);
        for (var t = 0.5; t <= 8.0; t += 0.5)
        {
            estimate = estimator.Update(Sample(t, files: 1000, bytes: 0, discovered: 50, pending: 10));
        }

        Assert.Equal(0, estimate.FilesPerSecond);
        Assert.Null(estimate.RoughEta);
    }

    [Fact]
    public void RateChange_UnstableUntilWindowSlides()
    {
        var estimator = new ScanProgressEstimator(warmup: TimeSpan.FromSeconds(2), window: TimeSpan.FromSeconds(6));

        // Phase 1 (0.5–3 s): 10 files/s. Phase 2 (3.5–9 s): 1000 files/s.
        for (var t = 0.5; t <= 3.0; t += 0.5)
        {
            estimator.Update(Sample(t, files: (long)(10 * t), bytes: 0, discovered: (long)(10000 + 5 * t), pending: (long)(10000 - 5 * t)));
        }

        var justAfterChange = default(ThroughputEstimate);
        for (var t = 3.5; t <= 3.5; t += 0.5)
        {
            justAfterChange = estimator.Update(Sample(t, files: 30 + (long)(1000 * (t - 3)), bytes: 0, discovered: 10000 + 5 * 3, pending: 10000 - 5 * 3));
        }

        Assert.Null(justAfterChange.RoughEta);

        var late = default(ThroughputEstimate);
        for (var t = 4.0; t <= 9.0; t += 0.5)
        {
            late = estimator.Update(Sample(t, files: 30 + (long)(1000 * (t - 3)), bytes: 0, discovered: (long)(10015 + 100.0 * (t - 3)), pending: (long)(9985 - 100.0 * (t - 3))));
        }

        Assert.NotNull(late.RoughEta);
    }
}
