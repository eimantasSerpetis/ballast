using System.Diagnostics;
using System.Globalization;
using System.Text;
using Ballast.Core.Scanning;

namespace Ballast.Cli;

/// <summary>
/// Live single-line progress readout on a 250 ms timer (≥2 updates/second), fed by the
/// latest scan snapshot. Honest counters only — never a percentage (decision 18); the
/// ETA appears only once <see cref="ScanProgressEstimator"/> deems throughput stable.
/// </summary>
internal sealed class ScanProgressDisplay : IProgress<ScanProgress>, IDisposable
{
    private readonly Stopwatch _stopwatch;
    private readonly ScanProgressEstimator _estimator = new();
    private readonly Timer _timer;
    private readonly bool _redirected;
    private readonly object _gate = new();
    private volatile ScanProgress? _latest;
    private int _rendering;
    private bool _stopped;
    private bool _rendered;

    public ScanProgressDisplay(Stopwatch stopwatch)
    {
        _stopwatch = stopwatch;
        _redirected = Console.IsOutputRedirected;
        _timer = new Timer(static state => ((ScanProgressDisplay)state!).Render(), this,
            TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250));
    }

    public void Report(ScanProgress value) => _latest = value;

    private void Render()
    {
        if (Interlocked.Exchange(ref _rendering, 1) != 0)
        {
            return;
        }

        try
        {
            var latest = _latest;
            if (latest is null)
            {
                return;
            }

            var estimate = _estimator.Update(new ScanSample(
                Files: latest.Files,
                Bytes: latest.Bytes,
                DirectoriesDiscovered: latest.DirectoriesDiscovered,
                DirectoriesPending: latest.DirectoriesPending,
                Errors: latest.Errors,
                Elapsed: _stopwatch.Elapsed));

            var line = BuildLine(latest, estimate);

            lock (_gate)
            {
                if (_stopped)
                {
                    return;
                }

                if (_redirected)
                {
                    Console.WriteLine(line);
                }
                else
                {
                    Console.Write('\r');
                    Console.Write(line);
                    _rendered = true;
                }
            }
        }
        catch
        {
            // Console may vanish (window closed, redirected oddities); never crash a scan over rendering.
        }
        finally
        {
            Interlocked.Exchange(ref _rendering, 0);
        }
    }

    private string BuildLine(ScanProgress progress, ThroughputEstimate estimate)
    {
        var builder = new StringBuilder();
        builder.Append(progress.Files.ToString("N0", CultureInfo.InvariantCulture));
        builder.Append(" files  ");
        builder.Append(Program.FormatSize(progress.Bytes));
        builder.Append("  ");
        builder.Append(FormatElapsed(_stopwatch.Elapsed));
        if (estimate.RoughEta is { } eta)
        {
            builder.Append("  ETA ~");
            builder.Append(FormatEta(eta));
        }
        builder.Append("  ");
        builder.Append(estimate.FilesPerSecond.ToString("N0", CultureInfo.InvariantCulture));
        builder.Append(" files/s");
        if (progress.Errors > 0)
        {
            builder.Append("  skipped: ");
            builder.Append(progress.Errors.ToString("N0", CultureInfo.InvariantCulture));
        }

        var prefix = builder.ToString();
        var dirText = progress.CurrentDirectory is null ? "" : "  current: " + progress.CurrentDirectory;
        return FitToConsole(prefix, dirText);
    }

    /// <summary>Keeps the counter prefix intact and tails the directory to the console width.</summary>
    private static string FitToConsole(string prefix, string directoryText)
    {
        var width = ConsoleWidth();
        if (width <= 0)
        {
            return prefix + directoryText;
        }

        var budget = width - 1;
        if (prefix.Length > budget)
        {
            return prefix[..budget];
        }

        var available = budget - prefix.Length;
        if (directoryText.Length <= available)
        {
            return prefix + directoryText.PadRight(available);
        }

        var ellipsis = "\u2026 ";
        if (available <= ellipsis.Length + 1)
        {
            return prefix;
        }

        return prefix + ellipsis + directoryText[^(available - ellipsis.Length)..];
    }

    private static int ConsoleWidth()
    {
        try
        {
            return Console.WindowWidth;
        }
        catch
        {
            return 0; // redirected or headless output
        }
    }

    internal static string FormatElapsed(TimeSpan elapsed)
    {
        var minutes = (int)(elapsed.TotalMinutes > 99 ? 99 : elapsed.TotalMinutes);
        return $"{minutes:D2}:{elapsed.Seconds:D2}";
    }

    internal static string FormatEta(TimeSpan eta)
    {
        if (eta < TimeSpan.FromMinutes(1))
        {
            return $"{Math.Max(1, (int)Math.Round(eta.TotalSeconds))} s";
        }

        if (eta < TimeSpan.FromHours(1))
        {
            return $"{(int)Math.Round(eta.TotalMinutes)} min";
        }

        return $"{eta.TotalHours.ToString("0.#", CultureInfo.InvariantCulture)} h";
    }

    public void Dispose()
    {
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        lock (_gate)
        {
            _stopped = true;
        }

        if (!_redirected && _rendered)
        {
            var width = ConsoleWidth();
            lock (_gate)
            {
                Console.Write('\r');
                if (width > 0)
                {
                    Console.Write(new string(' ', width - 1));
                    Console.Write('\r');
                }
            }
        }

        _timer.Dispose();
    }
}
