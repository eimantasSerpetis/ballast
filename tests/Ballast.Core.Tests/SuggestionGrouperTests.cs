using Ballast.Core.Rules;
using Xunit;

namespace Ballast.Core.Tests;

/// <summary>
/// Slice 31 grouping logic (decisions 72–74): folder rows from the scan root, the
/// "(scan root)" bucket, level expansion, both size-filter scopes, flat files view
/// (ordering + highest-risk merge across rules), paging, and folder resolution for adds.
/// </summary>
public sealed class SuggestionGrouperTests
{
    private const string Root = @"C:\root";

    private static Suggestion Suggestion(
        string id,
        SuggestionRisk risk,
        params (string Path, long Bytes)[] files)
    {
        var rule = new CleanupRule(
            Id: id,
            Category: "test",
            Description: id,
            Risk: risk,
            ExplanationTemplate: "{count} items, {size}",
            Criteria: RuleCriteria.Empty(RuleTarget.Files));
        var items = files
            .Select(f => new SuggestionItem(
                f.Path,
                IsDirectory: false,
                f.Bytes,
                EvidenceCount: 1,
                [new SuggestionEvidence(f.Path, f.Bytes, new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero))]))
            .ToList();
        return new Suggestion(rule, items, items.Sum(i => i.Bytes), "x");
    }

    private static IReadOnlyList<MatchedFile> Matched(params (string Path, long Bytes)[] files) =>
        files.Select(f => new MatchedFile(f.Path, f.Bytes, new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero))).ToList();

    private static readonly (string, long)[] Sample =
    [
        (@"C:\root\a\f1", 100),
        (@"C:\root\a\sub\f2", 300),
        (@"C:\root\b\f3", 200),
        (@"C:\root\direct.iso", 50),
    ];

    [Fact]
    public void TopLevel_GroupsByFirstSegment_BucketForRootFiles_SortsBytesDesc()
    {
        var page = SuggestionGrouper.GetFolderRows(Root, Matched(Sample), "", null, SuggestionScope.MatchedFiles, 0, 10)!;

        Assert.Equal(["C:\\root\\a", "C:\\root\\b", "C:\\root"], page.Rows.Select(r => r.Path));
        Assert.Equal([400L, 200L, 50L], page.Rows.Select(r => r.Bytes));
        Assert.Equal([2, 1, 1], page.Rows.Select(r => r.FileCount));
        Assert.All(page.Rows, r => Assert.True(r.IsDirectory));
        Assert.Equal(SuggestionGrouper.ScanRootBucketName, page.Rows[2].Name);
    }

    [Fact]
    public void Expansion_ShowsSubfoldersAndFiles_MixedBytesDesc()
    {
        var page = SuggestionGrouper.GetFolderRows(Root, Matched(Sample), @"C:\root\a", null, SuggestionScope.MatchedFiles, 0, 10)!;

        Assert.Equal([@"C:\root\a\sub", @"C:\root\a\f1"], page.Rows.Select(r => r.Path));
        Assert.True(page.Rows[0].IsDirectory);
        Assert.Equal(300, page.Rows[0].Bytes);
        Assert.Equal(1, page.Rows[0].FileCount);
        Assert.False(page.Rows[1].IsDirectory);
        Assert.Equal("f1", page.Rows[1].Name);
        Assert.Equal(1, page.Rows[1].FileCount);
        Assert.NotNull(page.Rows[1].ModifiedUtc);
    }

    [Fact]
    public void BucketExpansion_ListsOnlyRootDirectFiles()
    {
        var page = SuggestionGrouper.GetFolderRows(Root, Matched(Sample), Root, null, SuggestionScope.MatchedFiles, 0, 10)!;

        var row = Assert.Single(page.Rows);
        Assert.Equal(@"C:\root\direct.iso", row.Path);
        Assert.False(row.IsDirectory);
    }

    [Fact]
    public void UnknownPath_ReturnsNull()
    {
        Assert.Null(SuggestionGrouper.GetFolderRows(Root, Matched(Sample), @"C:\root\nope", null, SuggestionScope.MatchedFiles, 0, 10));
    }

    [Fact]
    public void MatchedFilesScope_FolderQualifiesBySingleLargeFile_FiguresFiltered()
    {
        var page = SuggestionGrouper.GetFolderRows(Root, Matched(Sample), "", 250, SuggestionScope.MatchedFiles, 0, 10)!;

        var row = Assert.Single(page.Rows);
        Assert.Equal(@"C:\root\a", row.Path);
        Assert.Equal(300, row.Bytes); // only sub\f2 (300) qualifies; f1 (100) is hidden
        Assert.Equal(1, row.FileCount);

        var expansion = SuggestionGrouper.GetFolderRows(Root, Matched(Sample), @"C:\root\a", 250, SuggestionScope.MatchedFiles, 0, 10)!;
        var only = Assert.Single(expansion.Rows);
        Assert.Equal(@"C:\root\a\sub", only.Path);

        Assert.Equal(1, page.ShownCount);
        Assert.Equal(300, page.ShownBytes);
        Assert.Equal(Sample.Length, page.MatchedCount);
        Assert.Equal(650, page.MatchedBytes);
    }

    [Fact]
    public void FolderTotalScope_FolderQualifiesBySum_FilesBelowLimitHidden()
    {
        var page = SuggestionGrouper.GetFolderRows(Root, Matched(Sample), "", 250, SuggestionScope.FolderTotal, 0, 10)!;

        // a (400) and b (200)? b is below 250 → only a; bucket 50 no.
        var row = Assert.Single(page.Rows);
        Assert.Equal(@"C:\root\a", row.Path);
        Assert.Equal(400, row.Bytes);
        Assert.Equal(2, row.FileCount);

        var expansion = SuggestionGrouper.GetFolderRows(Root, Matched(Sample), @"C:\root\a", 250, SuggestionScope.FolderTotal, 0, 10)!;
        var only = Assert.Single(expansion.Rows);
        Assert.Equal(@"C:\root\a\sub", only.Path); // f1 (100) is listed only when ≥ limit
        Assert.Equal(300, only.Bytes);
    }

    [Fact]
    public void Paging_ReturnsTenThenFifty_WithRemainingTotals()
    {
        var files = Enumerable.Range(0, 65)
            .Select(i => ($@"C:\root\many\f{i:D3}.bin", (long)(1000 - i)))
            .ToArray();

        var first = SuggestionGrouper.GetFolderRows(Root, Matched(files), @"C:\root\many", null, SuggestionScope.MatchedFiles, 0, 10)!;
        Assert.Equal(10, first.Rows.Count);
        Assert.Equal(1000, first.Rows[0].Bytes);
        Assert.Equal(55, first.RemainingCount);
        Assert.Equal(Enumerable.Range(10, 55).Sum(i => (long)(1000 - i)), first.RemainingBytes);

        var next = SuggestionGrouper.GetFolderRows(Root, Matched(files), @"C:\root\many", null, SuggestionScope.MatchedFiles, 10, 50)!;
        Assert.Equal(50, next.Rows.Count);
        Assert.Equal(5, next.RemainingCount);
        Assert.Equal(990, next.Rows[0].Bytes); // f010
    }

    [Fact]
    public void FilesView_SortsBytesDesc_AndPages()
    {
        var files = Matched(Sample);
        var first = SuggestionGrouper.GetFileRows(files, null, 0, 2);
        Assert.Equal([@"C:\root\a\sub\f2", @"C:\root\b\f3"], first.Rows.Select(r => r.Path));
        Assert.Equal(2, first.RemainingCount);
        Assert.Equal(150, first.RemainingBytes);
        Assert.Equal(4, first.MatchedCount);
        Assert.Equal(650, first.MatchedBytes);

        var filtered = SuggestionGrouper.GetFileRows(files, 250, 0, 10);
        var row = Assert.Single(filtered.Rows);
        Assert.Equal(300, row.Bytes);
        Assert.Equal(1, filtered.ShownCount);
    }

    [Fact]
    public void FilesAcrossRules_DedupesByPath_KeepsHighestRisk_OrderedBytesDesc()
    {
        var safe = Suggestion("safe", SuggestionRisk.Safe, (@"C:\root\a\f1", 100), (@"C:\root\b\shared", 500));
        var risky = Suggestion("risky", SuggestionRisk.Risky, (@"C:\root\b\shared", 500), (@"C:\root\c\f4", 300));

        var page = SuggestionGrouper.GetFilesAcrossRules([safe, risky], null, 0, 10);

        Assert.Equal([@"C:\root\b\shared", @"C:\root\c\f4", @"C:\root\a\f1"], page.Rows.Select(r => r.Path));
        Assert.Equal(SuggestionRisk.Risky, page.Rows[0].Risk);
        Assert.Equal(SuggestionRisk.Risky, page.Rows[1].Risk);
        Assert.Equal(SuggestionRisk.Safe, page.Rows[2].Risk);
        Assert.Equal(3, page.MatchedCount);
        Assert.Equal(900, page.MatchedBytes);
    }

    [Fact]
    public void FilesUnderFolder_NeverIncludesOtherFolders_AndHonorsFilters()
    {
        var files = Matched(Sample);
        var underA = SuggestionGrouper.FilesUnderFolder(Root, files, @"C:\root\a", null, SuggestionScope.MatchedFiles);
        Assert.Equal([@"C:\root\a\sub\f2", @"C:\root\a\f1"], underA.Select(f => f.Path));

        var bucket = SuggestionGrouper.FilesUnderFolder(Root, files, Root, null, SuggestionScope.MatchedFiles);
        var single = Assert.Single(bucket);
        Assert.Equal(@"C:\root\direct.iso", single.Path);

        var min = SuggestionGrouper.FilesUnderFolder(Root, files, @"C:\root\a", 250, SuggestionScope.MatchedFiles);
        Assert.Equal([@"C:\root\a\sub\f2"], min.Select(f => f.Path));

        var doomed = SuggestionGrouper.FilesUnderFolder(Root, files, @"C:\root\b", 500, SuggestionScope.FolderTotal);
        Assert.Empty(doomed);
    }
}
