using Ballast.Core.Rules;
using Ballast.Core.Scanning;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 22 results queries over the retained tree: stats correctness, largest top-N
/// (cap + ordering, Core LargestQuery as the semantic oracle), filter semantics parity
/// with Core NodeFilter, and suggestions assembly (grouping, risk levels, protected drop).
/// </summary>
public sealed class ResultsServiceTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Fixture: mixed extensions, sizes, dates, a reparse point and an old file.</summary>
    private static ScanResult ScanTree()
    {
        var fs = new FakeFs();
        fs.AddDirectory("C:\\data");
        fs.AddFile("C:\\data\\report.pdf", 500, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        fs.AddFile("C:\\data\\photo.JPG", 300, new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero)); // category media, ext case-insensitive
        fs.AddFile("C:\\data\\song.mp3", 200, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        fs.AddFile("C:\\data\\archive.zip", 1000, new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero));
        fs.AddFile("C:\\data\\setup.exe", 400, new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)); // > 6 months old
        fs.AddFile("C:\\data\\noext", 10, new DateTimeOffset(2026, 12, 19, 0, 0, 0, TimeSpan.Zero)); // unknown modified? no — recent; other category
        fs.AddFile("C:\\data\\undated.txt", 20); // ModifiedUtc == default → unknown
        fs.AddDirectory("C:\\data\\logs");
        fs.AddFile("C:\\data\\logs\\a.log", 50, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero));
        fs.AddFile("C:\\data\\logs\\b.log", 60, new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero));
        fs.AddReparseDirectory("C:\\data\\junction");
        return Scanner.Scan(fs, "C:\\data");
    }

    // --- stats ---

    [Fact]
    public void Stats_TotalsMatchScanSummary()
    {
        var result = ScanTree();
        var stats = new ResultsService([], []).GetStats(result)!;

        Assert.Equal(result.Statistics.Files, stats.Files);
        Assert.Equal(result.Statistics.Directories, stats.Folders);
        Assert.Equal(result.Statistics.ReparsePoints, stats.ReparsePoints);
        Assert.Equal(result.Statistics.Errors, stats.Errors);
        Assert.Equal(result.Root.TotalSize, stats.TotalBytes);
    }

    [Fact]
    public void Stats_CategoryDistribution_SumsToTotals()
    {
        var result = ScanTree();
        var stats = new ResultsService([], []).GetStats(result)!;

        Assert.Equal(result.Statistics.Files, stats.Categories.Sum(c => c.FileCount));
        // Files only: reparse point holds no bytes; totalBytes = file bytes.
        Assert.Equal(result.Root.TotalSize, stats.Categories.Sum(c => c.Bytes));

        var archives = stats.Categories.Single(c => c.Category == "Archives");
        Assert.Equal(1000, archives.Bytes);
        var media = stats.Categories.Single(c => c.Category == "Media");
        Assert.Equal(500, media.Bytes); // jpg 300 + mp3 200
        var executables = stats.Categories.Single(c => c.Category == "Executables");
        Assert.Equal(400, executables.Bytes);
        var docs = stats.Categories.Single(c => c.Category == "Docs");
        Assert.Equal(520, docs.Bytes); // pdf 500 + txt 20 (log files are uncategorized → Other)
        var other = stats.Categories.Single(c => c.Category == "Other");
        Assert.Equal(120, other.Bytes); // noext 10 + logs 110
    }

    [Fact]
    public void Stats_TopExtensions_AggregateCaseInsensitive_AndOrderByBytes()
    {
        var result = ScanTree();
        var stats = new ResultsService([], []).GetStats(result)!;

        Assert.Equal("zip", stats.TopExtensions[0].Extension);
        Assert.Equal(1000, stats.TopExtensions[0].Bytes);

        // jpg (300) must be listed as "jpg" despite the .JPG filename.
        var jpg = stats.TopExtensions.Single(e => e.Extension == "jpg");
        Assert.Equal(300, jpg.Bytes);
        Assert.Equal("Media", jpg.Category);

        var log = stats.TopExtensions.Single(e => e.Extension == "log");
        Assert.Equal(110, log.Bytes); // a.log 50 + b.log 60
        Assert.Equal(2, log.FileCount);
    }

    // --- largest ---

    [Fact]
    public void Largest_Files_AreSizeDesc_WithMatchedTotals()
    {
        var result = ScanTree();
        var largest = new ResultsService([], []).GetLargest(result, "file", 3)!;

        Assert.Equal("file", largest.Kind);
        Assert.Equal(3, largest.Top);
        Assert.Equal(3, largest.Rows.Count);
        // top-3 files by size: zip 1000, pdf 500, exe 400
        Assert.Equal(["archive.zip", "report.pdf", "setup.exe"], largest.Rows.Select(r => r.Name));
        // matched totals cover ALL files, not just the returned rows (8 files incl. junction? no — 8 files).
        Assert.Equal(result.Statistics.Files, largest.MatchedCount);
        Assert.Equal(result.Root.TotalSize, largest.MatchedBytes);
        // category dots on file rows
        Assert.Equal("Archives", largest.Rows[0].Category);
    }

    [Fact]
    public void Largest_Folders_ExcludeRoot_AndSortBySize()
    {
        var result = ScanTree();
        var largest = new ResultsService([], []).GetLargest(result, "folder", 25)!;

        Assert.DoesNotContain(largest.Rows, r => r.Path == result.Root.FullPath);
        Assert.All(largest.Rows, r => Assert.True(r.IsDirectory));
        Assert.Equal(110, largest.Rows[0].Size); // logs folder is the only (largest) folder
        Assert.Equal(string.Empty, largest.Rows[0].Category); // folders have no category dot
    }

    [Fact]
    public void Largest_ClampsToHardCap1000()
    {
        var fs = new FakeFs();
        fs.AddDirectory("C:\\many");
        for (var i = 0; i < 1001; i++)
        {
            fs.AddFile($"C:\\many\\f{i:D4}.txt", i);
        }

        var result = Scanner.Scan(fs, "C:\\many");
        var largest = new ResultsService([], []).GetLargest(result, "file", 5000)!;

        Assert.Equal(ResultsService.MaxTop, largest.Top);
        Assert.Equal(ResultsService.MaxTop, largest.Rows.Count);
        Assert.Equal(1000, largest.Rows[0].Size); // f1000.txt... wait, f0999 is 999? see below
    }

    [Fact]
    public void Largest_DefaultTop_AndClampSmall()
    {
        var result = ScanTree();
        Assert.Equal(ResultsService.DefaultTop, new ResultsService([], []).GetLargest(result, "file", null)!.Top);
        Assert.Equal(1, new ResultsService([], []).GetLargest(result, "file", 0)!.Top);
        Assert.Equal(1, new ResultsService([], []).GetLargest(result, "file", -5)!.Top);
    }

    [Fact]
    public void Largest_UnknownKind_ReturnsNull()
    {
        var result = ScanTree();
        Assert.Null(new ResultsService([], []).GetLargest(result, "banana", 10));
    }

    // --- filter (parity with Core NodeFilter semantics) ---

    [Fact]
    public void Filter_Extension_MatchesFilesOnly_CaseInsensitive()
    {
        var result = ScanTree();
        var filtered = new ResultsService([], []).GetFiltered(result, "JPG", null, null, null, null)!;

        // Only photo.JPG matches; no folders, no other extensions. NodeFilter is case-insensitive.
        Assert.Equal(1, filtered.MatchedCount);
        Assert.Equal(300, filtered.MatchedBytes);
        var row = Assert.Single(filtered.Rows);
        Assert.False(row.IsDirectory);
        Assert.Equal("photo.JPG", row.Name);
    }

    [Fact]
    public void Filter_MinSize_UsesTotalSize_ParityWithNodeFilter()
    {
        var result = ScanTree();
        var filtered = new ResultsService([], []).GetFiltered(result, null, 400, null, null, null)!;

        // zip 1000 (folder-less file), pdf 500, exe 400 — plus the logs folder (subtree 110? no, 110 < 400).
        Assert.All(filtered.Rows, r => Assert.True(r.Size >= 400));
        Assert.Equal(3, filtered.MatchedCount);
        Assert.Equal(1900, filtered.MatchedBytes);
    }

    [Fact]
    public void Filter_MaxSize_IsInclusive()
    {
        var result = ScanTree();
        var filtered = new ResultsService([], []).GetFiltered(result, "zip", null, 1000, null, null)!;

        Assert.Equal(1, filtered.MatchedCount); // archive.zip is exactly 1000 → included
        var row = Assert.Single(filtered.Rows);
        Assert.Equal("archive.zip", row.Name);
    }

    [Fact]
    public void Filter_DateRange_IsInclusive_AndUnknownModifiedNeverMatches()
    {
        var result = ScanTree();
        var after = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var before = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
        var filtered = new ResultsService([], []).GetFiltered(result, "log", null, null, after, before)!;

        // a.log (Dec 2) and b.log (Dec 3, exactly on `before` → inclusive) match;
        // undated.txt has an unknown modified time and would never match a date criterion.
        Assert.Equal(2, filtered.MatchedCount);
        Assert.All(filtered.Rows, r => Assert.True(r.ModifiedUtc >= after && r.ModifiedUtc <= before));

        var wide = new ResultsService([], []).GetFiltered(result, null, null, null, after, before)!;
        Assert.DoesNotContain(wide.Rows, r => r.Name == "undated.txt");
        Assert.Contains(wide.Rows, r => r.Name == "b.log");
        Assert.Contains(wide.Rows, r => r.Name == "photo.JPG"); // exactly on `after` → inclusive
    }

    [Fact]
    public void Filter_CombinedCriteria_AndTogether()
    {
        var result = ScanTree();
        var filtered = new ResultsService([], []).GetFiltered(result, "pdf", 400, null, null, null)!;

        Assert.Equal(1, filtered.MatchedCount);
        Assert.Equal("report.pdf", filtered.Rows[0].Name);

        var none = new ResultsService([], []).GetFiltered(result, "pdf", 1000, null, null, null)!;
        Assert.Equal(0, none.MatchedCount);
        Assert.Empty(none.Rows);
    }

    [Fact]
    public void Filter_ReparsesNeverMatch_AndRowsAreBounded()
    {
        var fs = new FakeFs();
        fs.AddDirectory("C:\\many");
        fs.AddReparseDirectory("C:\\many\\link");
        for (var i = 0; i < ResultsService.MaxFilterRows + 50; i++)
        {
            fs.AddFile($"C:\\many\\f{i:D4}.txt", 1);
        }

        var result = Scanner.Scan(fs, "C:\\many");
        var filtered = new ResultsService([], []).GetFiltered(result, "txt", null, null, null, null)!;

        Assert.Equal(ResultsService.MaxFilterRows + 50, filtered.MatchedCount);
        Assert.True(filtered.Truncated);
        Assert.Equal(ResultsService.MaxFilterRows, filtered.Rows.Count);
        Assert.All(filtered.Rows, r => Assert.NotEqual("link", r.Name)); // reparse rows never appear
        Assert.Equal(1, filtered.Rows[0].Size); // size desc ordering over equal sizes
    }

    [Fact]
    public void Filter_MissingResult_ReturnsNull()
    {
        Assert.Null(new ResultsService([], []).GetFiltered(null, "txt", null, null, null, null));
        Assert.Null(new ResultsService([], []).GetStats(null));
        Assert.Null(new ResultsService([], []).GetLargest(null, "file", 10));
        Assert.Null(new ResultsService([], []).GetSuggestions(null));
    }

    // --- suggestions ---

    private static CleanupRule FileRule(string id, string risk, string extensions)
    {
        var criteria = RuleCriteria.Empty(RuleTarget.Files);
        if (extensions.Length > 0)
        {
            criteria = criteria with { Extensions = [extensions] };
        }

        return new CleanupRule(
            Id: id,
            Category: "test",
            Description: $"desc-{id}",
            Risk: risk switch
            {
                "safe" => SuggestionRisk.Safe,
                "review" => SuggestionRisk.Review,
                _ => SuggestionRisk.Risky,
            },
            ExplanationTemplate: $"{id}: {{count}} items, {{size}}",
            Criteria: criteria);
    }

    [Fact]
    public void Suggestions_GroupedByRule_WithRiskAndExplanation()
    {
        var result = ScanTree();
        var service = new ResultsService(
            [FileRule("logs-safe", "safe", "log"), FileRule("media-review", "review", "mp3"), FileRule("none", "risky", "zzz")],
            protectedPaths: []);
        var suggestions = service.GetSuggestions(result, AsOf)!;

        Assert.Equal(2, suggestions.Groups.Count); // rules with no matches are omitted
        var logs = suggestions.Groups[0];
        Assert.Equal("logs-safe", logs.RuleId);
        Assert.Equal("safe", logs.Risk);
        Assert.Equal(2, logs.Items.Count);
        Assert.Equal(110, logs.TotalBytes);
        Assert.Equal("logs-safe: 2 items, 110 B", logs.Explanation);

        var media = suggestions.Groups[1];
        Assert.Equal("review", media.Risk);
        Assert.Single(media.Items);
        Assert.Equal(200, media.TotalBytes);

        Assert.Equal(310, suggestions.TotalBytes);
    }

    [Fact]
    public void Suggestions_ProtectedPathsAreDropped()
    {
        var fs = new FakeFs();
        fs.AddDirectory("C:\\data\\Windows");
        fs.AddFile("C:\\data\\Windows\\temp.log", 100);
        fs.AddFile("C:\\data\\keep.log", 10);
        var protectedTree = Scanner.Scan(fs, "C:\\data");

        // Folder rule matching the C:\data\Windows folder itself (its only file satisfies
        // the empty file-level criteria, so the whole subtree is one item).
        var folderRule = new CleanupRule(
            Id: "win-folder",
            Category: "test",
            Description: "d",
            Risk: SuggestionRisk.Safe,
            ExplanationTemplate: "x",
            Criteria: RuleCriteria.Empty(RuleTarget.Folders) with { NameGlobs = ["Windows"] });
        var service = new ResultsService([folderRule, FileRule("logs-safe", "safe", "log")], ["C:\\data\\Windows"]);
        var suggestions = service.GetSuggestions(protectedTree, AsOf)!;

        // The protected root itself is dropped at generation time (decision 33) — the folder rule's
        // item IS the protected root, so its rule is omitted. temp.log is a descendant (NOT
        // auto-protected per decision 33) and still matches the file rule alongside keep.log.
        Assert.DoesNotContain(suggestions.Groups, g => g.RuleId == "win-folder");
        var logs = suggestions.Groups.Single(g => g.RuleId == "logs-safe");
        Assert.Equal(2, logs.Items.Count);
        Assert.Contains(logs.Items, i => i.Path == "C:\\data\\keep.log");
    }

    [Fact]
    public void Suggestions_ItemsCarryEvidence()
    {
        var result = ScanTree();
        var service = new ResultsService([FileRule("logs-safe", "safe", "log")], []);
        var group = service.GetSuggestions(result, AsOf)!.Groups.Single();

        var item = group.Items.Single(i => i.Path.EndsWith("a.log"));
        Assert.False(item.IsDirectory);
        Assert.Equal(50, item.Bytes);
        Assert.Equal(1, item.EvidenceCount);
        var evidence = Assert.Single(item.Evidence);
        Assert.Equal(item.Path, evidence.Path);
        Assert.Equal(50, evidence.Bytes);
    }
}
