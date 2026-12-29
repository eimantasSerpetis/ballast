namespace Ballast.Desktop;

/// <summary>
/// Window icon (slice 28): Photino.NET 4.0.16's <c>SetIconFile(string)</c> takes a file
/// path, so the embedded <c>ballast.ico</c> is extracted once to
/// <c>%TEMP%\Ballast\ballast.ico</c> and handed to the window. Returns null (no icon)
/// if the resource is missing or the temp file cannot be written — never fatal.
/// </summary>
public static class WindowIcon
{
    private const string ResourceName = "Ballast.Desktop.ballast.ico";

    public static string? EnsureFile()
    {
        try
        {
            using var stream = typeof(WindowIcon).Assembly.GetManifestResourceStream(ResourceName);
            if (stream is null)
            {
                return null;
            }

            var dir = Path.Combine(Path.GetTempPath(), "Ballast");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "ballast.ico");
            if (!File.Exists(path) || new FileInfo(path).Length != stream.Length)
            {
                using var file = File.Create(path);
                stream.CopyTo(file);
            }

            return path;
        }
        catch
        {
            return null;
        }
    }
}
