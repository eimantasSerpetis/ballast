using Ballast.App.ViewModels;
using Ballast.Core.Scanning;

namespace Ballast.App.Tests;

public class ProgressViewModelTests
{
    private sealed class FakeClock
    {
        private TimeSpan _now;

        public TimeSpan Now => _now;

        public Func<TimeSpan> Getter => () => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }

    private static (ProgressViewModel Vm, FakeClock Clock) Create(double throttleSeconds = 0.1)
    {
        var clock = new FakeClock();
        var vm = new ProgressViewModel("C:\\", cancel: () => { }, throttleSeconds, clock.Getter);
        return (vm, clock);
    }

    [Fact]
    public void FirstObservation_UpdatesCountersAndSkippedBadge()
    {
        var (vm, clock) = Create();
        clock.Advance(TimeSpan.FromSeconds(1));
        vm.Observe(new ScanProgress(Files: 128_450, Bytes: 5_000_000, DirectoriesDiscovered: 500,
            DirectoriesPending: 120, Errors: 12, CurrentDirectory: @"C:\Users\me\AppData"));

        Assert.Equal("128,450 files", vm.FilesText);
        Assert.Equal("4.8 MB", vm.SizeText);
        Assert.Equal(@"C:\Users\me\AppData", vm.CurrentDirectory);
        Assert.Equal("12 items skipped (no access)", vm.SkippedText);
        Assert.True(vm.HasSkipped);
    }

    [Fact]
    public void Throttle_DropsUpdatesInsideTheInterval_KeepsLaterOnes()
    {
        var (vm, clock) = Create();
        clock.Advance(TimeSpan.FromSeconds(1));
        vm.Observe(new ScanProgress(100, 0, 0, 0, 0, @"C:\a"));
        var afterFirst = vm.FilesText;

        clock.Advance(TimeSpan.FromMilliseconds(50));
        vm.Observe(new ScanProgress(200, 0, 0, 0, 0, @"C:\b"));
        Assert.Equal(afterFirst, vm.FilesText); // inside the 100 ms throttle: not shown yet

        clock.Advance(TimeSpan.FromMilliseconds(100));
        vm.Observe(new ScanProgress(300, 0, 0, 0, 0, @"C:\c"));
        Assert.Equal("300 files", vm.FilesText);
    }

    [Fact]
    public void FinalSnapshot_AlwaysShownAndClearsCurrentDirectory()
    {
        var (vm, clock) = Create();
        clock.Advance(TimeSpan.FromSeconds(1));
        vm.Observe(new ScanProgress(100, 0, 0, 0, 0, @"C:\a"));

        clock.Advance(TimeSpan.FromMilliseconds(10)); // inside the throttle window
        vm.Observe(new ScanProgress(150, 0, 0, 0, 3, CurrentDirectory: null));

        Assert.Equal("150 files", vm.FilesText);
        Assert.Equal(string.Empty, vm.CurrentDirectory);
        Assert.Equal("3 items skipped (no access)", vm.SkippedText);
    }

    [Fact]
    public void Eta_IsAbsentDuringWarmup_AndAppearsOnceStable()
    {
        var (vm, clock) = Create();
        foreach (var progress in StableScanSeries(untilSeconds: 1.0))
        {
            clock.Advance(TimeSpan.FromSeconds(0.5));
            vm.Observe(progress);
        }

        Assert.False(vm.HasEta); // inside the 2 s warm-up

        foreach (var progress in StableScanSeries(fromSeconds: 1.5, untilSeconds: 10.0))
        {
            clock.Advance(TimeSpan.FromSeconds(0.5));
            vm.Observe(progress);
        }

        Assert.True(vm.HasEta);
        Assert.StartsWith("~", vm.EtaText);
        Assert.Contains("min", vm.EtaText);
    }

    [Fact]
    public void Tick_RefreshesElapsedClockBetweenSnapshots()
    {
        var (vm, clock) = Create();
        clock.Advance(TimeSpan.FromSeconds(0));
        vm.Tick();
        Assert.Equal("00:00", vm.ElapsedText);

        clock.Advance(TimeSpan.FromSeconds(65));
        vm.Tick();
        Assert.Equal("01:05", vm.ElapsedText);
    }

    /// <summary>
    /// A steady synthetic scan: 10 dirs/s completed, each discovering 0.9 subdirs on average,
    /// 1000 files/s. Throughput and branching are constant so the estimator's stability check passes.
    /// </summary>
    private static IEnumerable<ScanProgress> StableScanSeries(double fromSeconds = 0.5, double untilSeconds = 10.0)
    {
        for (var t = fromSeconds; t <= untilSeconds + 0.001; t += 0.5)
        {
            var completed = (long)(10 * t);
            var discovered = 1000 + (long)(9 * t);
            yield return new ScanProgress(
                Files: (long)(1000 * t),
                Bytes: (long)(1000 * t) * 4096,
                DirectoriesDiscovered: discovered,
                DirectoriesPending: discovered - completed,
                Errors: 0,
                CurrentDirectory: $@"C:\dir{t:0}");
        }
    }
}
