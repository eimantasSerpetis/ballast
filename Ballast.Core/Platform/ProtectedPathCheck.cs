namespace Ballast.Core.Platform;

/// <summary>
/// The hard-coded protected-path denylist (PROJECT_BRIEF §6, non-negotiable):
/// system locations that must never be suggested for cleanup. Implemented per OS in
/// Ballast.Platform; not overridable by rules or AI.
/// </summary>
public interface IProtectedPathSource
{
    /// <summary>The protected root paths for the current OS (normalized absolute paths).</summary>
    IReadOnlyList<string> GetProtectedPaths();

    /// <summary>
    /// True when <paramref name="path"/> is a protected root itself or an ancestor of one
    /// (e.g. "C:\Users" over the profile root). Descendants of protected roots are NOT
    /// automatically protected — otherwise every rule under a profile root (temp, caches)
    /// would be impossible; the roots themselves are what must never be suggested.
    /// </summary>
    bool IsProtected(string path);
}

/// <summary>Pure protected-path checks shared by the engine, tests, and later slices.</summary>
public static class ProtectedPathCheck
{
    /// <summary>
    /// True when <paramref name="path"/> equals a protected root or is a path-segment
    /// ancestor of one. Segment-boundary aware: "C:\WindowsEvil" is not protected by
    /// root "C:\Windows". Case-insensitive.
    /// </summary>
    public static bool IsProtected(string path, IReadOnlyList<string> protectedRoots)
    {
        var candidate = Normalize(path);
        if (candidate.Length == 0)
        {
            return false;
        }

        foreach (var root in protectedRoots)
        {
            var normalizedRoot = Normalize(root);
            if (normalizedRoot.Length == 0)
            {
                continue;
            }

            if (string.Equals(candidate, normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // Ancestor of a protected root: deleting it would take the root with it.
            if (normalizedRoot.Length > candidate.Length
                && normalizedRoot.StartsWith(candidate, StringComparison.OrdinalIgnoreCase)
                && normalizedRoot[candidate.Length] == '/')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when any of the paths is protected (see <see cref="IsProtected(string, IReadOnlyList{string})"/>).</summary>
    public static bool AnyProtected(IEnumerable<string> paths, IReadOnlyList<string> protectedRoots) =>
        paths.Any(p => IsProtected(p, protectedRoots));

    private static string Normalize(string path)
    {
        try
        {
            path = Path.GetFullPath(path);
        }
        catch
        {
            // Malformed input: keep the raw string; comparison still applies literally.
        }

        return path.Replace('\\', '/').TrimEnd('/');
    }
}
