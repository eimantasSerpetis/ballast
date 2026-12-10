using Ballast.Core.Scanning;

namespace Ballast.Core.Filters;

/// <summary>
/// Composable, pure filter over <see cref="SizeNode"/>s; criteria AND together.
/// Null criteria pass everything. The extension criterion applies to files only;
/// size compares the node's total size (a file's length equals its total size);
/// age compares last-write time against a caller-supplied "as of" instant so the
/// type stays deterministic and unit-testable. Entries with unknown modification
/// time never match an age criterion.
/// </summary>
public sealed record NodeFilter(string? Extension = null, long? MinSize = null, TimeSpan? MinAge = null)
{
    public static readonly NodeFilter None = new();

    public bool IsEmpty => Extension is null && MinSize is null && MinAge is null;

    /// <summary>Extension with a stable display form, e.g. "mp4" (no leading dot).</summary>
    public string ExtensionDisplay => Extension is null ? "" : Extension.TrimStart('.').ToLowerInvariant();

    public bool Matches(SizeNode node, DateTimeOffset asOfUtc)
    {
        if (MinSize is { } minSize && node.TotalSize < minSize)
        {
            return false;
        }

        if (MinAge is { } minAge
            && (node.ModifiedUtc == DateTimeOffset.MinValue
                || node.ModifiedUtc > asOfUtc - minAge))
        {
            return false;
        }

        if (Extension is not null)
        {
            if (node.IsDirectory || node.IsReparsePoint || !HasExtension(node.Name, Extension))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasExtension(string name, string filterExtension)
    {
        var filter = filterExtension.TrimStart('.');
        if (filter.Length == 0)
        {
            return false;
        }

        var dot = name.LastIndexOf('.');
        return dot >= 0
            && string.Equals(
                name.Substring(dot + 1),
                filter,
                StringComparison.OrdinalIgnoreCase);
    }
}
