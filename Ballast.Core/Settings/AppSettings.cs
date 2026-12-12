using System.Text.Json;

namespace Ballast.Core.Settings;

/// <summary>
/// User settings skeleton (slice 04). <see cref="Theme"/> is one of "system", "light", "dark"
/// (decision 17: Fluent 2 follows the system, user override lives here). <see cref="RecentTargets"/>
/// holds the Home screen's recent scan targets (slice 15 / decision 47): deduped on add,
/// newest first, capped at 5.
/// </summary>
public sealed record AppSettings(string Theme = "system", IReadOnlyList<string>? RecentTargets = null)
{
    public const string SystemTheme = "system";
    public const string LightTheme = "light";
    public const string DarkTheme = "dark";

    public const int MaxRecentTargets = 5;

    public static AppSettings Default { get; } = new();

    /// <summary>
    /// Returns settings with <paramref name="path"/> added as the newest recent target:
    /// an existing entry (case-insensitive path compare) moves to the front instead of
    /// duplicating, and the list never exceeds <see cref="MaxRecentTargets"/> entries.
    /// Blank paths are ignored.
    /// </summary>
    public AppSettings WithRecentTarget(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return this;
        }

        var current = RecentTargets ?? [];
        var kept = current.Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)).ToList();
        kept.Insert(0, path);
        if (kept.Count > MaxRecentTargets)
        {
            kept.RemoveRange(MaxRecentTargets, kept.Count - MaxRecentTargets);
        }

        return this with { RecentTargets = kept };
    }
}

/// <summary>Loads/saves <see cref="AppSettings"/> as JSON at an app-provided path. Missing or corrupt files fall back to defaults.</summary>
public sealed class SettingsStore(string filePath)
{
    public string FilePath { get; } = filePath;

    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return AppSettings.Default;
            }

            using var stream = File.OpenRead(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(stream, SerializerOptions);
            return settings ?? AppSettings.Default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return AppSettings.Default;
        }
    }

    public void Save(AppSettings settings)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = File.Create(FilePath);
        JsonSerializer.Serialize(stream, settings, SerializerOptions);
    }
}
