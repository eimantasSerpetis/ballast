using Ballast.Core.Formatting;

namespace Ballast.Core.Rules;

/// <summary>Per-file evidence backing a suggestion item.</summary>
public sealed record SuggestionEvidence(string FilePath, long Bytes, DateTimeOffset ModifiedUtc);

/// <summary>
/// One concrete suggestion item: a matched file or a matched folder subtree.
/// <see cref="EvidenceCount"/> counts all matching files; <see cref="Evidence"/>
/// keeps at most <see cref="EvidenceCap"/> entries for display.
/// </summary>
public sealed record SuggestionItem(
    string FullPath,
    bool IsDirectory,
    long Bytes,
    int EvidenceCount,
    IReadOnlyList<SuggestionEvidence> Evidence)
{
    public const int EvidenceCap = 200;
}

/// <summary>
/// Rule evaluation outcome: all items matched by one rule, their total size, and a
/// human explanation rendered from the rule's explanation template.
/// </summary>
public sealed record Suggestion(
    CleanupRule Rule,
    IReadOnlyList<SuggestionItem> Items,
    long TotalBytes,
    string Explanation)
{
    /// <summary>Renders an explanation template, substituting {count} and {size}.</summary>
    public static string RenderExplanation(string template, int itemCount, long totalBytes) =>
        template
            .Replace("{count}", itemCount.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{size}", DisplayFormat.FormatSize(totalBytes), StringComparison.Ordinal);
}
