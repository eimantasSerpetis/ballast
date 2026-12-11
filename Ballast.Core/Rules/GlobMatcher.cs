using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Ballast.Core.Rules;

/// <summary>
/// Anchored glob matcher for rule criteria, shared by tests and real runs so the
/// semantics can never drift. Path globs match the full path, name globs the entry
/// name. Comparison is case-insensitive and culture-invariant (Windows-style);
/// backslashes and slashes are treated identically.
/// Tokens: '**' matches any number of whole path segments (as a full segment) or
/// anything at the end; '*' matches any characters except '/'; '?' matches exactly
/// one character except '/'. Patterns are anchored at both ends.
/// </summary>
public static class GlobMatcher
{
    private static readonly ConcurrentDictionary<string, Regex> RegexCache = new(StringComparer.Ordinal);

    public static bool MatchesAnyPath(IReadOnlyList<string> globs, string fullPath)
    {
        if (globs.Count == 0)
        {
            return true; // no constraint
        }

        for (var i = 0; i < globs.Count; i++)
        {
            if (MatchesPath(globs[i], fullPath))
            {
                return true;
            }
        }

        return false;
    }

    public static bool MatchesAnyName(IReadOnlyList<string> globs, string name)
    {
        if (globs.Count == 0)
        {
            return true; // no constraint
        }

        for (var i = 0; i < globs.Count; i++)
        {
            if (MatchesName(globs[i], name))
            {
                return true;
            }
        }

        return false;
    }

    public static bool MatchesPath(string glob, string fullPath) =>
        Match(glob, NormalizePath(fullPath));

    public static bool MatchesName(string glob, string name) =>
        Match(glob, name.Replace('\\', '/'));

    private static bool Match(string glob, string input)
    {
        if (string.IsNullOrWhiteSpace(glob))
        {
            return false;
        }

        return RegexCache.GetOrAdd(glob, Compile).IsMatch(input);
    }

    private static Regex Compile(string glob) =>
        new(Translate(glob), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static string NormalizePath(string path) =>
        path.Replace('\\', '/').TrimEnd('/');

    private static string Translate(string glob)
    {
        var sb = new System.Text.StringBuilder(glob.Length + 16);
        sb.Append('^');
        var i = 0;
        while (i < glob.Length)
        {
            if (i + 3 <= glob.Length && glob[i] == '*' && glob[i + 1] == '*' && glob[i + 2] == '/')
            {
                // Zero or more whole segments followed by a slash.
                sb.Append("(?:[^/]*/)*");
                i += 3;
            }
            else if (i + 2 <= glob.Length && glob[i] == '*' && glob[i + 1] == '*')
            {
                sb.Append(".*");
                i += 2;
            }
            else if (glob[i] == '*')
            {
                sb.Append("[^/]*");
                i++;
            }
            else if (glob[i] == '?')
            {
                sb.Append("[^/]");
                i++;
            }
            else
            {
                sb.Append(Regex.Escape(glob[i].ToString()));
                i++;
            }
        }

        sb.Append('$');
        return sb.ToString();
    }
}
