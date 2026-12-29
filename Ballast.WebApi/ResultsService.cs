using System.Runtime.CompilerServices;
using Ballast.Core.Filters;
using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Ballast.Core.Scanning;
using Ballast.Core.Visualization;

namespace Ballast.WebApi;

/// <summary>
/// Read-only queries over one finished scan's retained tree (slice 22): stats,
/// largest top-N, filter queries, and rule-engine suggestions. All server-side —
/// every method returns bounded DTOs, never a tree dump. Pure views over the
/// cached tree; the filesystem is never touched.
/// </summary>
public sealed class ResultsService
{
    /// <summary>Hard cap for the largest top-N selector (decision 58).</summary>
    public const int MaxTop = 1000;
    public const int DefaultTop = 100;

    /// <summary>Filter results return totals over all matches but at most this many rows.</summary>
    public const int MaxFilterRows = 500;

    /// <summary>How many individual extensions the stats endpoint lists (rest aggregates into categories).</summary>
    public const int TopExtensionCount = 30;

    private readonly IReadOnlyList<CleanupRule> _rules;
    private readonly IReadOnlyList<string> _protectedPaths;
    private readonly ConditionalWeakTable<ScanResult, EvaluatedCache> _evaluated = new();

    private sealed class EvaluatedCache
    {
        public required IReadOnlyList<Suggestion> Suggestions { get; init; }
    }

    public ResultsService(IReadOnlyList<CleanupRule> rules, IReadOnlyList<string> protectedPaths)
    {
        _rules = rules;
        _protectedPaths = protectedPaths;
    }

    private IReadOnlyList<Suggestion> EvaluateCached(ScanResult result) =>
        _evaluated.GetValue(
            result,
            r => new EvaluatedCache
            {
                Suggestions = RuleEngine.Evaluate(r.Root, _rules, DateTimeOffset.UtcNow, _protectedPaths),
            }).Suggestions;

    /// <summary>Totals (identical to the scan summary) + extension-category distribution + top extensions.</summary>
    public Dtos.StatsDto? GetStats(ScanResult? result)
    {
        if (result is null)
        {
            return null;
        }

        var perCategory = new Dictionary<ExtensionCategory, (long Count, long Bytes)>();
        var perExtension = new Dictionary<string, (string Category, long Count, long Bytes)>(StringComparer.Ordinal);
        foreach (var category in ExtensionCategoryClassifier.All)
        {
            perCategory[category] = (0, 0);
        }

        WalkBelow(result.Root, node =>
        {
            if (node.IsDirectory)
            {
                return;
            }

            var category = ExtensionCategoryClassifier.Classify(node.Name);
            var (count, bytes) = perCategory[category];
            perCategory[category] = (count + 1, bytes + node.TotalSize);

            var dot = node.Name.LastIndexOf('.');
            if (dot >= 0 && dot < node.Name.Length - 1)
            {
                var ext = node.Name[(dot + 1)..].ToLowerInvariant();
                var (eCat, eCount, eBytes) = perExtension.TryGetValue(ext, out var existing)
                    ? existing
                    : (ExtensionCategoryClassifier.DisplayName(category), 0, 0);
                perExtension[ext] = (eCat, eCount + 1, eBytes + node.TotalSize);
            }
        });

        return new Dtos.StatsDto(
            Files: result.Statistics.Files,
            Folders: result.Statistics.Directories,
            TotalBytes: result.Root.TotalSize,
            ReparsePoints: result.Statistics.ReparsePoints,
            Errors: result.Statistics.Errors,
            Categories: perCategory
                .Select(kv => new Dtos.CategoryStatDto(
                    Category: ExtensionCategoryClassifier.DisplayName(kv.Key),
                    FileCount: kv.Value.Count,
                    Bytes: kv.Value.Bytes))
                .ToList(),
            TopExtensions: perExtension
                .OrderByDescending(kv => kv.Value.Bytes)
                .ThenByDescending(kv => kv.Value.Count)
                .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Take(TopExtensionCount)
                .Select(kv => new Dtos.ExtensionStatDto(
                    Extension: kv.Key,
                    Category: kv.Value.Category,
                    FileCount: kv.Value.Count,
                    Bytes: kv.Value.Bytes))
                .ToList());
    }

    /// <summary>
    /// Top-N files or folders via Core <see cref="LargestQuery"/> (size desc, ordinal tie-break).
    /// <paramref name="top"/> is clamped to 1..<see cref="MaxTop"/>; unknown <paramref name="kind"/> returns null.
    /// </summary>
    public Dtos.LargestDto? GetLargest(ScanResult? result, string kind, int? top)
    {
        if (result is null)
        {
            return null;
        }

        var count = Math.Clamp(top ?? DefaultTop, 1, MaxTop);
        var asOf = DateTimeOffset.UtcNow;
        IReadOnlyList<SizeNode> rows;
        long matchedCount;
        long matchedBytes;
        bool isFiles;
        switch (kind.Trim().ToLowerInvariant())
        {
            case "file":
                isFiles = true;
                rows = LargestQuery.TopFiles(result.Root, count, NodeFilter.None, asOf);
                var fileTotals = LargestQuery.FileTotals(result.Root, NodeFilter.None, asOf);
                matchedCount = fileTotals.Count;
                matchedBytes = fileTotals.Bytes;
                break;
            case "folder":
                isFiles = false;
                rows = LargestQuery.TopFolders(result.Root, count, NodeFilter.None, asOf);
                var folderTotals = LargestQuery.FolderTotals(result.Root, NodeFilter.None, asOf);
                matchedCount = folderTotals.Count;
                matchedBytes = folderTotals.Bytes;
                break;
            default:
                return null;
        }

        return new Dtos.LargestDto(
            Kind: isFiles ? "file" : "folder",
            Top: count,
            MatchedCount: matchedCount,
            MatchedBytes: matchedBytes,
            Rows: rows.Select(n => ToRow(n, isFiles)).ToList());
    }

    /// <summary>
    /// Filter query over the tree using Core <see cref="NodeFilter"/> semantics for
    /// ext/minSize (files only for ext; size compares total size); maxSize/after/before
    /// are extra predicates mirroring the same rules (inclusive bounds; entries with an
    /// unknown modification time never match a date criterion). Both files and folders
    /// can match (folders carry subtree sizes); totals cover ALL matches, rows are capped.
    /// </summary>
    public Dtos.FilterResultDto? GetFiltered(
        ScanResult? result,
        string? ext,
        long? minSize,
        long? maxSize,
        DateTimeOffset? after,
        DateTimeOffset? before)
    {
        if (result is null)
        {
            return null;
        }

        var filter = new NodeFilter(
            Extension: string.IsNullOrWhiteSpace(ext) ? null : ext.TrimStart('.').ToLowerInvariant(),
            MinSize: minSize);
        var asOf = DateTimeOffset.UtcNow;

        var matches = new List<SizeNode>();
        WalkBelow(result.Root, node =>
        {
            if (node.IsReparsePoint || !filter.Matches(node, asOf))
            {
                return;
            }

            if (maxSize is { } max && node.TotalSize > max)
            {
                return;
            }

            if ((after is not null || before is not null)
                && (node.ModifiedUtc == DateTimeOffset.MinValue
                    || (after is { } a && node.ModifiedUtc < a)
                    || (before is { } b && node.ModifiedUtc > b)))
            {
                return;
            }

            matches.Add(node);
        });

        matches.Sort(static (a, b) =>
        {
            var bySize = b.TotalSize.CompareTo(a.TotalSize);
            return bySize != 0 ? bySize : string.CompareOrdinal(a.Name, b.Name);
        });

        var rows = matches.Take(MaxFilterRows).Select(n => ToRow(n, isFiles: !n.IsDirectory)).ToList();
        return new Dtos.FilterResultDto(
            MatchedCount: matches.Count,
            MatchedBytes: matches.Sum(n => n.TotalSize),
            Truncated: matches.Count > rows.Count,
            Rows: rows);
    }

    /// <summary>
    /// Rule-engine suggestions over the retained tree (Core <see cref="RuleEngine"/>);
    /// protected/ancestor items were already dropped by the engine. Never re-stats the disk.
    /// </summary>
    public Dtos.SuggestionsDto? GetSuggestions(ScanResult? result, DateTimeOffset? asOfUtc = null)
    {
        if (result is null)
        {
            return null;
        }

        var evaluated = RuleEngine.Evaluate(result.Root, _rules, asOfUtc ?? DateTimeOffset.UtcNow, _protectedPaths);
        var groups = new List<Dtos.SuggestionGroupDto>();
        foreach (var s in evaluated)
        {
            groups.Add(ToGroup(s));
        }

        return new Dtos.SuggestionsDto(TotalBytes: groups.Sum(g => g.TotalBytes), Groups: groups);
    }

    // --- Slice 31: suggestion summaries / grouped rows / folder-group queueing ---

    /// <summary>Group summaries only (no item arrays): rule, risk, explanation, counts, layout.</summary>
    public Dtos.SuggestionSummariesDto? GetSuggestionSummaries(ScanResult? result)
    {
        if (result is null)
        {
            return null;
        }

        var evaluated = EvaluateCached(result);
        var groups = evaluated
            .Select(s => new Dtos.SuggestionSummaryGroupDto(
                RuleId: s.Rule.Id,
                Category: s.Rule.Category,
                Description: s.Rule.Description,
                Risk: s.Rule.Risk.ToString().ToLowerInvariant(),
                Explanation: s.Explanation,
                ItemCount: s.Items.Count,
                TotalBytes: s.TotalBytes,
                Layout: s.Rule.Criteria.Target == RuleTarget.Folders ? "folders" : "files"))
            .ToList();
        return new Dtos.SuggestionSummariesDto(
            TotalBytes: groups.Sum(g => g.TotalBytes),
            Groups: groups);
    }

    /// <summary>
    /// One page of suggestion rows for a rule (slice 31, decisions 72–73).
    /// File rules: folder grouping (<paramref name="view"/> folders) or flat files view;
    /// folder-subtree rules pass through as one row per folder. Null for unknown rule/path.
    /// </summary>
    public Dtos.SuggestionRowsDto? GetSuggestionRows(
        ScanResult? result,
        string ruleId,
        string? path,
        int? offset,
        int? limit,
        string view,
        long? minBytes,
        SuggestionScope scope)
    {
        if (result is null)
        {
            return null;
        }

        var suggestion = EvaluateCached(result).FirstOrDefault(
            s => string.Equals(s.Rule.Id, ruleId, StringComparison.Ordinal));
        if (suggestion is null)
        {
            return null;
        }

        var off = offset ?? 0;
        var lim = limit ?? SuggestionGrouper.DefaultPageSize;

        if (suggestion.Rule.Criteria.Target == RuleTarget.Folders)
        {
            // Folder-subtree rules: one row per folder; the folder itself is queueable.
            var rows = suggestion.Items
                .Where(i => minBytes is not { } min || min <= 0 || i.Bytes >= min)
                .OrderByDescending(i => i.Bytes)
                .ThenBy(i => i.FullPath, StringComparer.Ordinal)
                .ToList();
            var clampedOffset = Math.Max(0, off);
            var clampedLimit = Math.Clamp(lim <= 0 ? SuggestionGrouper.DefaultPageSize : lim, 1, SuggestionGrouper.MaxPageSize);
            var pageItems = rows.Skip(clampedOffset).Take(clampedLimit).ToList();
            var remaining = rows.Skip(Math.Min(rows.Count, clampedOffset + pageItems.Count)).ToList();
            var dtoRows = pageItems.Select(i => new Dtos.SuggestionRowDto(
                Path: i.FullPath,
                Name: NodeNameOf(i.FullPath),
                IsDirectory: i.IsDirectory,
                Bytes: i.Bytes,
                FileCount: Math.Max(1, i.EvidenceCount),
                ModifiedUtc: null,
                IsProtected: ProtectedPathCheck.IsProtected(i.FullPath, _protectedPaths))).ToList();
            return new Dtos.SuggestionRowsDto(
                RuleId: ruleId,
                View: view,
                Path: path ?? string.Empty,
                Offset: clampedOffset,
                Limit: clampedLimit,
                RemainingCount: remaining.Count,
                RemainingBytes: remaining.Sum(i => i.Bytes),
                MatchedCount: suggestion.Items.Count,
                MatchedBytes: suggestion.TotalBytes,
                ShownCount: rows.Count,
                ShownBytes: rows.Sum(i => i.Bytes),
                Rows: dtoRows);
        }

        var files = SuggestionGrouper.MatchedFiles(suggestion);
        GroupedPage page;
        if (string.Equals(view, "files", StringComparison.OrdinalIgnoreCase))
        {
            page = SuggestionGrouper.GetFileRows(files, minBytes, off, lim);
        }
        else
        {
            var folderPage = SuggestionGrouper.GetFolderRows(result.Root.FullPath, files, path, minBytes, scope, off, lim);
            if (folderPage is null)
            {
                return null;
            }

            page = folderPage;
        }

        return new Dtos.SuggestionRowsDto(
            RuleId: ruleId,
            View: view,
            Path: path ?? string.Empty,
            Offset: Math.Max(0, off),
            Limit: Math.Clamp(lim <= 0 ? SuggestionGrouper.DefaultPageSize : lim, 1, SuggestionGrouper.MaxPageSize),
            RemainingCount: page.RemainingCount,
            RemainingBytes: page.RemainingBytes,
            MatchedCount: page.MatchedCount,
            MatchedBytes: page.MatchedBytes,
            ShownCount: page.ShownCount,
            ShownBytes: page.ShownBytes,
            Rows: page.Rows.Select(r => new Dtos.SuggestionRowDto(
                Path: r.Path,
                Name: r.Name,
                IsDirectory: r.IsDirectory,
                Bytes: r.Bytes,
                FileCount: r.FileCount,
                ModifiedUtc: r.ModifiedUtc,
                IsProtected: ProtectedPathCheck.IsProtected(r.Path, _protectedPaths))).ToList());
    }

    /// <summary>
    /// Resolves what POST /api/queue/add-suggestion queues (decision 74): every matched file
    /// under the folder with the rule's risk and filter applied; never the folder itself.
    /// Folder-subtree rules queue the matching folder item itself. Null for unknown rule/folder.
    /// </summary>
    public IReadOnlyList<Dtos.QueueItemDto>? ResolveSuggestionAdd(
        ScanResult? result,
        string scanId,
        string ruleId,
        string? folderPath,
        long? minBytes,
        SuggestionScope scope)
    {
        if (result is null)
        {
            return null;
        }

        var suggestion = EvaluateCached(result).FirstOrDefault(
            s => string.Equals(s.Rule.Id, ruleId, StringComparison.Ordinal));
        if (suggestion is null)
        {
            return null;
        }

        var risk = suggestion.Rule.Risk.ToString().ToLowerInvariant();
        if (suggestion.Rule.Criteria.Target == RuleTarget.Folders)
        {
            var folder = suggestion.Items.FirstOrDefault(
                i => string.Equals(i.FullPath.TrimEnd('\\', '/'), (folderPath ?? string.Empty).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));
            if (folder is null)
            {
                return null;
            }

            if (minBytes is { } min && min > 0 && folder.Bytes < min)
            {
                return [];
            }

            return [new Dtos.QueueItemDto(folder.FullPath, true, folder.Bytes, risk, scanId)];
        }

        var files = SuggestionGrouper.MatchedFiles(suggestion);
        var underFolder = SuggestionGrouper.FilesUnderFolder(
            result.Root.FullPath, files, folderPath, minBytes, scope);
        return underFolder
            .Select(f => new Dtos.QueueItemDto(f.Path, false, f.Bytes, risk, scanId))
            .ToList();
    }

    private static string NodeNameOf(string path)
    {
        var normalized = path.Replace('/', '\\').TrimEnd('\\');
        var index = normalized.LastIndexOf('\\');
        return index >= 0 ? normalized[(index + 1)..] : normalized;
    }

    private Dtos.SuggestionGroupDto ToGroup(Suggestion s)
    {
        var items = new List<Dtos.SuggestionItemDto>(s.Items.Count);
        foreach (var item in s.Items)
        {
            var evidence = new List<Dtos.SuggestionEvidenceDto>(item.Evidence.Count);
            foreach (var e in item.Evidence)
            {
                evidence.Add(new Dtos.SuggestionEvidenceDto(e.FilePath, e.Bytes, e.ModifiedUtc));
            }

            items.Add(new Dtos.SuggestionItemDto(
                Path: item.FullPath,
                IsDirectory: item.IsDirectory,
                Bytes: item.Bytes,
                EvidenceCount: item.EvidenceCount,
                Evidence: evidence,
                IsProtected: ProtectedPathCheck.IsProtected(item.FullPath, _protectedPaths)));
        }

        return new Dtos.SuggestionGroupDto(
            RuleId: s.Rule.Id,
            Category: s.Rule.Category,
            Description: s.Rule.Description,
            Risk: s.Rule.Risk.ToString().ToLowerInvariant(),
            Explanation: s.Explanation,
            TotalBytes: s.TotalBytes,
            Items: items);
    }

    private static void WalkBelow(SizeNode root, Action<SizeNode> visit)
    {
        // Visits every node below root (root excluded): files and folders. Reparse
        // folders are visited as rows but never descended into (the scanner didn't either).
        foreach (var child in root.Children)
        {
            visit(child);
            if (child.IsDirectory && !child.IsReparsePoint)
            {
                WalkBelow(child, visit);
            }
        }
    }

    private Dtos.ResultRowDto ToRow(SizeNode node, bool isFiles)
    {
        var category = isFiles && !node.IsDirectory
            ? ExtensionCategoryClassifier.DisplayName(ExtensionCategoryClassifier.Classify(node.Name))
            : string.Empty;
        return new Dtos.ResultRowDto(
            Name: node.Name,
            Path: node.FullPath,
            IsDirectory: node.IsDirectory,
            Size: node.TotalSize,
            ModifiedUtc: node.ModifiedUtc,
            Category: category,
            IsReparsePoint: node.IsReparsePoint,
            IsProtected: ProtectedPathCheck.IsProtected(node.FullPath, _protectedPaths));
    }
}
