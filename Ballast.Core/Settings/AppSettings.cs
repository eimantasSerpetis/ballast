using System.Text.Json;

namespace Ballast.Core.Settings;

/// <summary>
/// User settings skeleton (slice 04). <see cref="Theme"/> is one of "system", "light", "dark"
/// (decision 17: Fluent 2 follows the system, user override lives here).
/// </summary>
public sealed record AppSettings(string Theme = "system")
{
    public const string SystemTheme = "system";
    public const string LightTheme = "light";
    public const string DarkTheme = "dark";

    public static AppSettings Default { get; } = new();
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
