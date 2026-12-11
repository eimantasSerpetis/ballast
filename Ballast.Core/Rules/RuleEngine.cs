using Ballast.Core.Platform;
using Ballast.Core.Scanning;

namespace Ballast.Core.Rules;

/// <summary>
/// Evaluates cleanup rules over a scanned size tree (pure, read-only, testable with
/// synthetic trees). Folder-target rules match whole subtrees with per-file evidence;
/// file-target rules match individual files. Any item that is itself a protected path
/// or an ancestor of one is dropped at generation time (not overridable).
/// </summary>
public static class RuleEngine
{
    public static IReadOnlyList<Suggestion> Evaluate(
        SizeNode root,
        IReadOnlyList<CleanupRule> rules,
        DateTimeOffset asOfUtc,
        IReadOnlyList<string> protectedPaths)
    {
        var results = new List<Suggestion>();
        foreach (var rule in rules)
        {
            var items = new List<SuggestionItem>();
            if (rule.Criteria.Target == RuleTarget.Folders)
            {
                CollectFolderMatches(root, rule.Criteria, asOfUtc, items);
            }
            else
            {
                CollectFileMatches(root, rule.Criteria, asOfUtc, items);
            }

            var kept = items
                .Where(i => !ProtectedPathCheck.IsProtected(i.FullPath, protectedPaths))
                .ToList();
            if (kept.Count == 0)
            {
                continue;
            }

            var total = kept.Sum(i => i.Bytes);
            results.Add(new Suggestion(
                rule,
                kept,
                total,
                Suggestion.RenderExplanation(rule.ExplanationTemplate, kept.Count, total)));
        }

        return results;
    }

    private static void CollectFolderMatches(
        SizeNode node, RuleCriteria criteria, DateTimeOffset asOfUtc, List<SuggestionItem> items)
    {
        if (!node.IsDirectory || node.IsReparsePoint)
        {
            return;
        }

        if (GlobMatcher.MatchesAnyPath(criteria.PathGlobs, node.FullPath)
            && GlobMatcher.MatchesAnyName(criteria.NameGlobs, node.Name)
            && SubtreeFullyMatches(node, criteria, asOfUtc, out var evidenceCount, out var evidence))
        {
            // Whole subtree covered by one item; nested matches inside are redundant.
            items.Add(new SuggestionItem(node.FullPath, true, node.TotalSize, evidenceCount, evidence));
            return;
        }

        foreach (var child in node.Children)
        {
            CollectFolderMatches(child, criteria, asOfUtc, items);
        }
    }

    private static void CollectFileMatches(
        SizeNode node, RuleCriteria criteria, DateTimeOffset asOfUtc, List<SuggestionItem> items)
    {
        if (node.IsDirectory)
        {
            if (node.IsReparsePoint)
            {
                return; // never descend into reparse points (they have no scanned children anyway)
            }

            foreach (var child in node.Children)
            {
                CollectFileMatches(child, criteria, asOfUtc, items);
            }

            return;
        }

        if (node.IsReparsePoint
            || !GlobMatcher.MatchesAnyPath(criteria.PathGlobs, node.FullPath)
            || !GlobMatcher.MatchesAnyName(criteria.NameGlobs, node.Name)
            || !FileMatchesCriteria(node, criteria, asOfUtc))
        {
            return;
        }

        items.Add(new SuggestionItem(
            node.FullPath,
            false,
            node.TotalSize,
            EvidenceCount: 1,
            [new SuggestionEvidence(node.FullPath, node.TotalSize, node.ModifiedUtc)]));
    }

    /// <summary>
    /// True when every file in the subtree satisfies the rule's file-level criteria
    /// (extension, size, age). Directories with enumeration errors or incomplete totals
    /// make the subtree ambiguous and fail the check (over-approximate drop). Reparse
    /// points are ignored: they were never followed, hold no scanned bytes, and deleting
    /// the link itself does not touch the target.
    /// </summary>
    private static bool SubtreeFullyMatches(
        SizeNode dir,
        RuleCriteria criteria,
        DateTimeOffset asOfUtc,
        out int evidenceCount,
        out IReadOnlyList<SuggestionEvidence> evidence)
    {
        var collected = new List<SuggestionEvidence>();
        var count = 0;
        var ok = Visit(dir);
        evidenceCount = count;
        evidence = collected;
        return ok;

        bool Visit(SizeNode node)
        {
            if (node.IsDirectory)
            {
                if (node.IsReparsePoint)
                {
                    return true;
                }

                if (node.HasErrors || !node.IsComplete)
                {
                    return false; // unknown contents — never suggest wholesale deletion
                }

                foreach (var child in node.Children)
                {
                    if (!Visit(child))
                    {
                        return false;
                    }
                }

                return true;
            }

            if (node.IsReparsePoint)
            {
                return true; // ignored: no scanned bytes, deleting the link never touches the target
            }

            if (!FileMatchesCriteria(node, criteria, asOfUtc))
            {
                return false;
            }

            count++;
            if (collected.Count < SuggestionItem.EvidenceCap)
            {
                collected.Add(new SuggestionEvidence(node.FullPath, node.TotalSize, node.ModifiedUtc));
            }

            return true;
        }
    }

    private static bool FileMatchesCriteria(SizeNode file, RuleCriteria criteria, DateTimeOffset asOfUtc)
    {
        if (criteria.Extensions.Count > 0 && !MatchesExtension(file.Name, criteria.Extensions))
        {
            return false;
        }

        if (criteria.ExcludeExtensions.Count > 0 && MatchesExtension(file.Name, criteria.ExcludeExtensions))
        {
            return false;
        }

        if (criteria.MinSizeBytes is { } minSize && file.TotalSize < minSize)
        {
            return false;
        }

        if (criteria.MaxSizeBytes is { } maxSize && file.TotalSize > maxSize)
        {
            return false;
        }

        if (criteria.MinAgeDays is { } minAgeDays
            && (file.ModifiedUtc == DateTimeOffset.MinValue
                || file.ModifiedUtc > asOfUtc - TimeSpan.FromDays(minAgeDays)))
        {
            return false;
        }

        return true;
    }

    private static bool MatchesExtension(string name, IReadOnlyList<string> extensions)
    {
        var dot = name.LastIndexOf('.');
        if (dot < 0)
        {
            return false;
        }

        var actual = name.AsSpan(dot + 1);
        foreach (var candidate in extensions)
        {
            var expected = candidate.TrimStart('.');
            if (expected.Length > 0
                && actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
