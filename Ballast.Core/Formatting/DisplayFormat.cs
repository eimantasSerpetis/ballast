using System.Globalization;

namespace Ballast.Core.Formatting;

/// <summary>
/// Human-readable display formatting shared by the CLI and the App.
/// Culture-invariant so output and unit tests are deterministic.
/// </summary>
public static class DisplayFormat
{
    private static readonly string[] SizeUnits = ["B", "KB", "MB", "GB", "TB"];

    public static string FormatSize(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < SizeUnits.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{value.ToString("0", CultureInfo.InvariantCulture)} {SizeUnits[unit]}"
            : $"{value.ToString("0.0", CultureInfo.InvariantCulture)} {SizeUnits[unit]}";
    }

    /// <summary>mm:ss up to 99:59, then h:mm:ss.</summary>
    public static string FormatElapsed(TimeSpan elapsed)
    {
        if (elapsed.TotalHours >= 1)
        {
            return $"{(int)elapsed.TotalHours}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
        }

        var minutes = Math.Min((int)elapsed.TotalMinutes, 99);
        return $"{minutes:D2}:{elapsed.Seconds:D2}";
    }

    /// <summary>Coarse ETA: seconds under a minute, minutes under an hour, otherwise hours.</summary>
    public static string FormatEta(TimeSpan eta)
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
}
