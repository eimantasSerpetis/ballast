using System.Diagnostics;
using System.Globalization;
using Ballast.Core.Formatting;
using Ballast.Core.Scanning;

namespace Ballast.App.ViewModels;

/// <summary>
/// Screen 2: honest scan counters (decision 18) — no fake percentage, the bar is merely an
/// animation. Throughput and rough ETA come from <see cref="ScanProgressEstimator"/>; UI
/// property updates are throttled (default 100 ms) so the dispatcher never floods.
/// </summary>
public sealed class ProgressViewModel : ViewModelBase
{
    private readonly ScanProgressEstimator _estimator = new();
    private readonly Func<TimeSpan> _clock;
    private readonly Action _cancel;
    private readonly double _throttleSeconds;
    private double _lastUpdateSeconds;

    public ProgressViewModel(string scanPath, Action cancel, double throttleSeconds = 0.1, Func<TimeSpan>? clock = null)
    {
        Title = $"Scanning {scanPath}";
        _cancel = cancel;
        _throttleSeconds = throttleSeconds;
        if (clock is null)
        {
            var stopwatch = Stopwatch.StartNew();
            _clock = () => stopwatch.Elapsed;
        }
        else
        {
            _clock = clock;
        }

        CancelCommand = new RelayCommand(() => _cancel());
        UpdateDisplay(new ScanProgress(0, 0, 0, 0, 0, null), default);
    }

    public string Title { get; }

    public RelayCommand CancelCommand { get; }

    public string FilesText { get; private set; } = "0 files";

    public string SizeText { get; private set; } = "0 B";

    public string ElapsedText { get; private set; } = "00:00";

    public string RateText { get; private set; } = "0 files/s";

    public string EtaText { get; private set; } = string.Empty;

    public bool HasEta => EtaText.Length > 0;

    public string CurrentDirectory { get; private set; } = string.Empty;

    public string SkippedText { get; private set; } = string.Empty;

    public bool HasSkipped => SkippedText.Length > 0;

    /// <summary>
    /// Feeds one scan snapshot. Estimates and UI updates are throttled to the configured
    /// interval; the final snapshot (no current directory) always goes through.
    /// </summary>
    public void Observe(ScanProgress progress)
    {
        var elapsed = _clock();
        var now = elapsed.TotalSeconds;
        var final = progress.CurrentDirectory is null;
        if (!final && now - _lastUpdateSeconds < _throttleSeconds)
        {
            return;
        }

        _lastUpdateSeconds = now;
        var estimate = _estimator.Update(new ScanSample(
            Files: progress.Files,
            Bytes: progress.Bytes,
            DirectoriesDiscovered: progress.DirectoriesDiscovered,
            DirectoriesPending: progress.DirectoriesPending,
            Errors: progress.Errors,
            Elapsed: elapsed));
        UpdateDisplay(progress, estimate);
    }

    /// <summary>Keeps the elapsed clock alive between scan snapshots (view timer, 250 ms).</summary>
    public void Tick() => ElapsedText = DisplayFormat.FormatElapsed(_clock());

    private void UpdateDisplay(ScanProgress progress, ThroughputEstimate estimate)
    {
        FilesText = progress.Files.ToString("N0", CultureInfo.InvariantCulture) + " files";
        SizeText = DisplayFormat.FormatSize(progress.Bytes);
        ElapsedText = DisplayFormat.FormatElapsed(_clock());
        RateText = estimate.FilesPerSecond.ToString("N0", CultureInfo.InvariantCulture) + " files/s";
        EtaText = estimate.RoughEta is { } eta ? "~" + DisplayFormat.FormatEta(eta) : string.Empty;
        CurrentDirectory = progress.CurrentDirectory ?? string.Empty;
        SkippedText = progress.Errors == 0
            ? string.Empty
            : progress.Errors.ToString("N0", CultureInfo.InvariantCulture) + " items skipped (no access)";
    }
}
