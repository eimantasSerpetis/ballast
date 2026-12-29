namespace Ballast.Core.Rules;

/// <summary>Size-filter scope on the Suggestions tab (decision 73).</summary>
public enum SuggestionScope
{
    /// <summary>A folder qualifies when at least one matched file inside is ≥ the limit; figures count only qualifying files.</summary>
    MatchedFiles,

    /// <summary>A folder qualifies when the sum of its matched bytes is ≥ the limit.</summary>
    FolderTotal,
}

/// <summary>One matched file of a file-target rule (slice 31 grouping input).</summary>
public sealed record MatchedFile(string Path, long Bytes, DateTimeOffset ModifiedUtc);

/// <summary>One grouped row: a folder row or a matched file row.</summary>
public sealed record GroupedRow(
    string Path,
    string Name,
    bool IsDirectory,
    long Bytes,
    int FileCount,
    DateTimeOffset? ModifiedUtc);

/// <summary>One page of grouped rows plus the remaining ("… more") totals and header counters.</summary>
public sealed record GroupedPage(
    IReadOnlyList<GroupedRow> Rows,
    int RemainingCount,
    long RemainingBytes,
    int MatchedCount,
    long MatchedBytes,
    int ShownCount,
    long ShownBytes);

/// <summary>One row of the flat files view across a column's rules (carries the highest rule risk).</summary>
public sealed record FilesViewRow(string Path, long Bytes, DateTimeOffset ModifiedUtc, SuggestionRisk Risk);

public sealed record FilesViewPage(
    IReadOnlyList<FilesViewRow> Rows,
    int RemainingCount,
    long RemainingBytes,
    int MatchedCount,
    long MatchedBytes);

/// <summary>
/// Pure grouping over a file-target rule's matches (slice 31, decisions 72–74). Folder rows
/// start at the scan root (first path segment); files directly in the root form the
/// "(scan root)" bucket. All figures are computed from the full match list; the size filter
/// only changes what is displayed. Rows sort bytes desc with an ordinal path tie-break.
/// </summary>
public static class SuggestionGrouper
{
    public const string ScanRootBucketName = "(scan root)";
    public const int DefaultPageSize = 10;
    public const int MaxPageSize = 500;

    private sealed class Branch
    {
        public required string Path { get; init; }
        public required string Name { get; init; }
        public Dictionary<string, Branch> Subfolders { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<MatchedFile> Files { get; } = [];
        public long TotalBytes;
        public int TotalCount;
        public long QualBytes;
        public int QualCount;
    }

    /// <summary>Extracts the matched files of a file-target suggestion (evidence carries modified time).</summary>
    public static IReadOnlyList<MatchedFile> MatchedFiles(Suggestion suggestion)
    {
        var files = new List<MatchedFile>(suggestion.Items.Count);
        foreach (var item in suggestion.Items)
        {
            var modified = item.Evidence.Count > 0 ? item.Evidence[0].ModifiedUtc : DateTimeOffset.MinValue;
            files.Add(new MatchedFile(item.FullPath, item.Bytes, modified));
        }

        return files;
    }

    /// <summary>
    /// One level of folder rows. <paramref name="path"/> "" = scan-root level (top-level folder
    /// rows + bucket); the scan root path = the "(scan root)" bucket's files; any other path =
    /// one folder row expansion. Returns null for an unknown path.
    /// </summary>
    public static GroupedPage? GetFolderRows(
        string scanRoot,
        IReadOnlyList<MatchedFile> files,
        string? path,
        long? minBytes,
        SuggestionScope scope,
        int offset,
        int limit)
    {
        var root = BuildTree(scanRoot, files, minBytes, scope);
        var rootTrim = TrimRoot(scanRoot);
        var requested = (path ?? string.Empty).Trim();
        var topRows = BuildTopRows(root, scope, minBytes);

        List<GroupedRow> levelRows;
        if (requested.Length == 0)
        {
            levelRows = topRows;
        }
        else if (Normalize(requested) == rootTrim)
        {
            // "(scan root)" bucket expansion: direct files only, files ≥ limit.
            levelRows = root.Files
                .Where(f => QualifiesFile(f, minBytes))
                .Select(FileRow)
                .OrderByDescending(r => r.Bytes)
                .ThenBy(r => r.Path, StringComparer.Ordinal)
                .ToList();
        }
        else
        {
            var branch = FindBranch(root, requested, rootTrim);
            if (branch is null)
            {
                return null;
            }

            levelRows = BuildChildRows(branch, scope, minBytes);
        }

        var matchedCount = files.Count;
        var matchedBytes = files.Sum(f => f.Bytes);
        var shownCount = scope == SuggestionScope.FolderTotal
            ? topRows.Sum(r => r.FileCount)
            : files.Count(f => QualifiesFile(f, minBytes));
        var shownBytes = scope == SuggestionScope.FolderTotal
            ? topRows.Sum(r => r.Bytes)
            : files.Where(f => QualifiesFile(f, minBytes)).Sum(f => f.Bytes);

        return Page(levelRows, offset, limit, matchedCount, matchedBytes, shownCount, shownBytes);
    }

    /// <summary>Flat files view for one rule: qualifying files bytes desc, paged.</summary>
    public static GroupedPage GetFileRows(
        IReadOnlyList<MatchedFile> files,
        long? minBytes,
        int offset,
        int limit)
    {
        var qualifying = files
            .Where(f => QualifiesFile(f, minBytes))
            .OrderByDescending(f => f.Bytes)
            .ThenBy(f => f.Path, StringComparer.Ordinal)
            .Select(FileRow)
            .ToList();

        var matchedBytes = files.Sum(f => f.Bytes);
        return Page(
            qualifying,
            offset,
            limit,
            matchedCount: files.Count,
            matchedBytes: matchedBytes,
            shownCount: qualifying.Count,
            shownBytes: qualifying.Sum(r => r.Bytes));
    }

    /// <summary>
    /// Files view across several rules (a risk column): largest matched files, deduped by path
    /// and carrying the highest risk among the rules that matched them.
    /// </summary>
    public static FilesViewPage GetFilesAcrossRules(
        IReadOnlyList<Suggestion> suggestions,
        long? minBytes,
        int offset,
        int limit)
    {
        var byPath = new Dictionary<string, (MatchedFile File, SuggestionRisk Risk)>(StringComparer.OrdinalIgnoreCase);
        foreach (var suggestion in suggestions)
        {
            foreach (var file in MatchedFiles(suggestion))
            {
                if (byPath.TryGetValue(file.Path, out var existing))
                {
                    byPath[file.Path] = (existing.File, MaxRisk(existing.Risk, suggestion.Rule.Risk));
                }
                else
                {
                    byPath[file.Path] = (file, suggestion.Rule.Risk);
                }
            }
        }

        var all = byPath.Values.ToList();
        var qualifying = all
            .Where(e => QualifiesFile(e.File, minBytes))
            .OrderByDescending(e => e.File.Bytes)
            .ThenBy(e => e.File.Path, StringComparer.Ordinal)
            .ToList();

        var (off, lim) = ClampPage(offset, limit);
        var pageRows = qualifying
            .Skip(off)
            .Take(lim)
            .Select(e => new FilesViewRow(e.File.Path, e.File.Bytes, e.File.ModifiedUtc, e.Risk))
            .ToList();
        var startOfRemaining = Math.Min(qualifying.Count, off + pageRows.Count);
        var remaining = qualifying.Skip(startOfRemaining).ToList();

        return new FilesViewPage(
            pageRows,
            RemainingCount: remaining.Count,
            RemainingBytes: remaining.Sum(e => e.File.Bytes),
            MatchedCount: all.Count,
            MatchedBytes: all.Sum(e => e.File.Bytes));
    }

    /// <summary>
    /// Matched files under a folder for queueing (decision 74): direct files only for the
    /// scan-root bucket, every matched file below any other folder, filtered by the size
    /// filter (folder-total scope never qualifies a folder whose total is below the limit).
    /// </summary>
    public static IReadOnlyList<MatchedFile> FilesUnderFolder(
        string scanRoot,
        IReadOnlyList<MatchedFile> files,
        string? folderPath,
        long? minBytes,
        SuggestionScope scope)
    {
        var rootTrim = TrimRoot(scanRoot);
        var folderTrim = TrimRoot(folderPath ?? string.Empty);
        if (folderTrim.Length == 0)
        {
            return [];
        }

        var isBucket = string.Equals(folderTrim, rootTrim, StringComparison.OrdinalIgnoreCase);
        var folderSegments = isBucket ? [] : RelativeSegments(scanRoot, folderTrim);

        bool Under(IReadOnlyList<string> segments)
        {
            if (isBucket)
            {
                return segments.Count == 1; // directly in the scan root
            }

            if (folderSegments.Length == 0 || segments.Count <= folderSegments.Length)
            {
                return false;
            }

            for (var i = 0; i < folderSegments.Length; i++)
            {
                if (!string.Equals(segments[i], folderSegments[i], StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        var under = files.Where(f =>
        {
            var segments = RelativeSegments(scanRoot, f.Path);
            return Under(segments);
        }).ToList();

        if (scope == SuggestionScope.FolderTotal && PositiveLimit(minBytes) is { } limit
            && under.Sum(f => f.Bytes) < limit)
        {
            return [];
        }

        return under
            .Where(f => QualifiesFile(f, minBytes))
            .OrderByDescending(f => f.Bytes)
            .ThenBy(f => f.Path, StringComparer.Ordinal)
            .ToList();
    }

    private static Branch BuildTree(
        string scanRoot,
        IReadOnlyList<MatchedFile> files,
        long? minBytes,
        SuggestionScope scope)
    {
        var rootTrim = TrimRoot(scanRoot);
        var root = new Branch { Path = rootTrim, Name = ScanRootBucketName };

        foreach (var file in files)
        {
            var segments = RelativeSegments(scanRoot, file.Path);
            if (segments.Length == 0)
            {
                continue;
            }

            if (segments.Length == 1)
            {
                root.Files.Add(file);
                continue;
            }

            var current = root;
            var path = rootTrim;
            for (var i = 0; i < segments.Length - 1; i++)
            {
                var segment = segments[i];
                if (!current.Subfolders.TryGetValue(segment, out var child))
                {
                    path = path.Length == 0 ? segment : $"{path}\\{segment}";
                    child = new Branch { Path = path, Name = segment };
                    current.Subfolders.Add(segment, child);
                }
                else
                {
                    path = child.Path;
                }

                current = child;
            }

            current.Files.Add(file);
        }

        Aggregate(root, minBytes, scope);
        return root;
    }

    private static void Aggregate(Branch branch, long? minBytes, SuggestionScope scope)
    {
        branch.TotalBytes = branch.Files.Sum(f => f.Bytes);
        branch.TotalCount = branch.Files.Count;
        branch.QualBytes = branch.Files.Where(f => QualifiesFile(f, minBytes)).Sum(f => f.Bytes);
        branch.QualCount = branch.Files.Count(f => QualifiesFile(f, minBytes));
        foreach (var child in branch.Subfolders.Values)
        {
            Aggregate(child, minBytes, scope);
            branch.TotalBytes += child.TotalBytes;
            branch.TotalCount += child.TotalCount;
            branch.QualBytes += child.QualBytes;
            branch.QualCount += child.QualCount;
        }
    }

    private static List<GroupedRow> BuildTopRows(Branch root, SuggestionScope scope, long? minBytes)
    {
        var rows = new List<GroupedRow>();
        foreach (var child in root.Subfolders.Values)
        {
            var row = FolderRow(child, scope, minBytes);
            if (row is not null)
            {
                rows.Add(row);
            }
        }

        // "(scan root)" bucket: files sitting directly in the scan root (never subfolders).
        var directQualCount = root.Files.Count(f => QualifiesFile(f, minBytes));
        var directQualBytes = root.Files.Where(f => QualifiesFile(f, minBytes)).Sum(f => f.Bytes);
        var directTotalCount = root.Files.Count;
        var directTotalBytes = root.Files.Sum(f => f.Bytes);
        if (scope == SuggestionScope.MatchedFiles)
        {
            if (directQualCount > 0)
            {
                rows.Add(new GroupedRow(
                    root.Path,
                    ScanRootBucketName,
                    IsDirectory: true,
                    directQualBytes,
                    directQualCount,
                    ModifiedUtc: null));
            }
        }
        else if (directTotalCount > 0 && QualifiesTotal(directTotalBytes, minBytes))
        {
            rows.Add(new GroupedRow(
                root.Path,
                ScanRootBucketName,
                IsDirectory: true,
                directTotalBytes,
                directTotalCount,
                ModifiedUtc: null));
        }

        return Sort(rows);
    }

    private static List<GroupedRow> BuildChildRows(Branch branch, SuggestionScope scope, long? minBytes)
    {
        var rows = new List<GroupedRow>();
        foreach (var child in branch.Subfolders.Values)
        {
            var row = FolderRow(child, scope, minBytes);
            if (row is not null)
            {
                rows.Add(row);
            }
        }

        foreach (var file in branch.Files)
        {
            if (QualifiesFile(file, minBytes))
            {
                rows.Add(FileRow(file));
            }
        }

        return Sort(rows);
    }

    private static GroupedRow? FolderRow(Branch branch, SuggestionScope scope, long? minBytes)
    {
        if (scope == SuggestionScope.MatchedFiles)
        {
            return branch.QualCount > 0
                ? new GroupedRow(branch.Path, branch.Name, IsDirectory: true, branch.QualBytes, branch.QualCount, null)
                : null;
        }

        return branch.TotalCount > 0 && QualifiesTotal(branch.TotalBytes, minBytes)
            ? new GroupedRow(branch.Path, branch.Name, IsDirectory: true, branch.TotalBytes, branch.TotalCount, null)
            : null;
    }

    private static GroupedRow FileRow(MatchedFile file) =>
        new(file.Path, NameOf(file.Path), IsDirectory: false, file.Bytes, 1, file.ModifiedUtc);

    private static List<GroupedRow> Sort(List<GroupedRow> rows) =>
        rows.OrderByDescending(r => r.Bytes)
            .ThenBy(r => r.Path, StringComparer.Ordinal)
            .ToList();

    private static GroupedPage Page(
        List<GroupedRow> rows,
        int offset,
        int limit,
        int matchedCount,
        long matchedBytes,
        int shownCount,
        long shownBytes)
    {
        var (off, lim) = ClampPage(offset, limit);
        var pageRows = rows.Skip(off).Take(lim).ToList();
        var startOfRemaining = Math.Min(rows.Count, off + pageRows.Count);
        var remaining = rows.Skip(startOfRemaining).ToList();
        return new GroupedPage(
            pageRows,
            RemainingCount: remaining.Count,
            RemainingBytes: remaining.Sum(r => r.Bytes),
            MatchedCount: matchedCount,
            MatchedBytes: matchedBytes,
            ShownCount: shownCount,
            ShownBytes: shownBytes);
    }

    private static (int Offset, int Limit) ClampPage(int offset, int limit) =>
        (Math.Max(0, offset), Math.Clamp(limit <= 0 ? DefaultPageSize : limit, 1, MaxPageSize));

    private static bool QualifiesFile(MatchedFile file, long? minBytes) =>
        PositiveLimit(minBytes) is not { } limit || file.Bytes >= limit;

    private static bool QualifiesTotal(long totalBytes, long? minBytes) =>
        PositiveLimit(minBytes) is not { } limit || totalBytes >= limit;

    private static long? PositiveLimit(long? minBytes) =>
        minBytes is { } limit && limit > 0 ? limit : null;

    private static SuggestionRisk MaxRisk(SuggestionRisk a, SuggestionRisk b) => (SuggestionRisk)Math.Max((int)a, (int)b);

    private static string TrimRoot(string path) =>
        Normalize(path).TrimEnd('\\');

    private static string Normalize(string path) => path.Replace('/', '\\');

    private static Branch? FindBranch(Branch root, string path, string rootTrim)
    {
        var target = Normalize(path).TrimEnd('\\');
        if (target.Length == 0)
        {
            return root;
        }

        if (target.Equals(rootTrim, StringComparison.OrdinalIgnoreCase))
        {
            return root;
        }

        var segments = RelativeSegments(root.Path, target);
        if (segments.Length == 0)
        {
            return null;
        }

        var current = root;
        foreach (var segment in segments)
        {
            if (!current.Subfolders.TryGetValue(segment, out var next))
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    /// <summary>Path segments below the scan root; empty when the path is not under the root.</summary>
    private static string[] RelativeSegments(string scanRoot, string fullPath)
    {
        var rootTrim = TrimRoot(scanRoot);
        var target = Normalize(fullPath).TrimEnd('\\');
        if (rootTrim.Length == 0)
        {
            return target.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        }

        if (target.Equals(rootTrim, StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var prefix = rootTrim + "\\";
        if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        return target[prefix.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string NameOf(string path)
    {
        var normalized = Normalize(path).TrimEnd('\\');
        var index = normalized.LastIndexOf('\\');
        return index >= 0 ? normalized[(index + 1)..] : normalized;
    }
}
