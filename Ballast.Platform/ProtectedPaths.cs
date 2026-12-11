using Ballast.Core.Platform;

namespace Ballast.Platform;

/// <summary>
/// Hard-coded per-OS protected-path denylist (PROJECT_BRIEF §6; docs/suggestion-engine.md).
/// Windows list is the primary target; Linux/macOS lists are compile-tested stubs
/// (owner tests Windows only — decision 2). Not overridable by rules or AI.
/// </summary>
public static class ProtectedPaths
{
    public static IReadOnlyList<string> GetForCurrentOs()
    {
        if (OperatingSystem.IsWindows())
        {
            return GetWindows();
        }

        if (OperatingSystem.IsLinux())
        {
            return GetLinux();
        }

        if (OperatingSystem.IsMacOS())
        {
            return GetMacOS();
        }

        return [];
    }

    private static IReadOnlyList<string> GetWindows()
    {
        var paths = new List<string>();
        Add(paths, Environment.GetFolderPath(Environment.SpecialFolder.Windows));       // C:\Windows
        Add(paths, Environment.GetFolderPath(Environment.SpecialFolder.System));        // C:\Windows\System32
        Add(paths, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        Add(paths, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        Add(paths, Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles));
        Add(paths, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)); // C:\ProgramData
        Add(paths, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));   // C:\Users\<me>
        return paths;
    }

    private static IReadOnlyList<string> GetLinux() =>
        [
            "/bin",
            "/boot",
            "/etc",
            "/lib",
            "/lib64",
            "/sbin",
            "/srv",
            "/usr",
            "/var",
            "/home",
            "/root",
        ];

    private static IReadOnlyList<string> GetMacOS() =>
        [
            "/System",
            "/Library",
            "/usr",
            "/bin",
            "/sbin",
            "/etc",
            "/private",
            "/Users",
        ];

    private static void Add(List<string> paths, string path)
    {
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            paths.Add(path);
        }
    }
}
