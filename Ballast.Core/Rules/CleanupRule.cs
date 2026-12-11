namespace Ballast.Core.Rules;

/// <summary>Risk classification of a cleanup suggestion (docs/suggestion-engine.md).</summary>
public enum SuggestionRisk
{
    /// <summary>Re-creatable data (temp, caches); OS/apps rebuild it.</summary>
    Safe,

    /// <summary>Plausibly wanted (old downloads, installers); user must judge.</summary>
    Review,

    /// <summary>Plausible data loss if wrong; inline warning, never bulk-selectable.</summary>
    Risky,
}

/// <summary>What kind of entries a rule matches.</summary>
public enum RuleTarget
{
    /// <summary>Rule criteria match individual files; each match is its own suggestion item.</summary>
    Files,

    /// <summary>Rule criteria match a directory; the whole subtree is one suggestion item
    /// and every file inside must satisfy the file-level criteria (per-file evidence).</summary>
    Folders,
}

/// <summary>
/// Match criteria of a rule. All specified criteria must hold (AND); empty/omitted
/// lists and null bounds pass everything. Path globs are anchored full-path globs
/// (see <see cref="GlobMatcher"/>), name globs apply to the entry name only.
/// </summary>
public sealed record RuleCriteria(
    RuleTarget Target,
    IReadOnlyList<string> PathGlobs,
    IReadOnlyList<string> NameGlobs,
    IReadOnlyList<string> Extensions,
    IReadOnlyList<string> ExcludeExtensions,
    long? MinSizeBytes,
    long? MaxSizeBytes,
    double? MinAgeDays)
{
    public static RuleCriteria Empty(RuleTarget target) =>
        new(target, [], [], [], [], null, null, null);
}

/// <summary>A cleanup rule as data (JSON embedded resource, decision 11).</summary>
public sealed record CleanupRule(
    string Id,
    string Category,
    string Description,
    SuggestionRisk Risk,
    string ExplanationTemplate,
    RuleCriteria Criteria);
