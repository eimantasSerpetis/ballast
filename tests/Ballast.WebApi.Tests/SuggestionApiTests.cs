using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ballast.Core.Rules;
using Ballast.Core.Scanning;
using Ballast.WebApi;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 31 suggestions rework: summary payload has no item arrays, grouped rows paging,
/// both filter scopes, folder-subtree pass-through, add-suggestion queues files only
/// (never the folder), protected re-check, dedupe, and 404s.
/// </summary>
public sealed class SuggestionApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public SuggestionApiTests(WebApplicationFactory<Program> factory) => _factory = factory;

    private const string Root = @"C:\data";

    private static ScanResult BuildTree()
    {
        var fs = new FakeFs();
        fs.AddDirectory(@"C:\data");
        fs.AddDirectory(@"C:\data\old");
        fs.AddDirectory(@"C:\data\other");
        fs.AddFile(@"C:\data\old\a.iso", 400);
        fs.AddFile(@"C:\data\old\b.iso", 100);
        fs.AddFile(@"C:\data\other\c.iso", 200);
        fs.AddFile(@"C:\data\rootfile.iso", 50);
        return Scanner.Scan(fs, Root);
    }

    private static CleanupRule FileRule(string id, SuggestionRisk risk = SuggestionRisk.Review)
    {
        var criteria = RuleCriteria.Empty(RuleTarget.Files) with { Extensions = ["iso"] };
        return new CleanupRule(id, "cat", id, risk, "{count} items, {size}", criteria);
    }

    private static CleanupRule FolderRule() => new(
        "folders", "cat", "folders", SuggestionRisk.Safe, "{count} items, {size}",
        RuleCriteria.Empty(RuleTarget.Folders) with { NameGlobs = ["old"] });

    [Fact]
    public void Summaries_ContainRuleInfo_AndNoItemArrays()
    {
        var service = new ResultsService([FileRule("iso-review")], []);
        var summaries = service.GetSuggestionSummaries(BuildTree())!;
        var group = Assert.Single(summaries.Groups);

        Assert.Equal("iso-review", group.RuleId);
        Assert.Equal("review", group.Risk);
        Assert.Equal(4, group.ItemCount);
        Assert.Equal(750, group.TotalBytes);
        Assert.Equal("files", group.Layout);
        Assert.Equal(750, summaries.TotalBytes);

        var json = JsonSerializer.Serialize(summaries, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.DoesNotContain("\"items\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"evidence\"", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rows_FolderGrouping_PagingBounds_AndUnknowns()
    {
        var result = BuildTree();
        var service = new ResultsService([FileRule("iso-review")], []);

        var first = service.GetSuggestionRows(result, "iso-review", "", 0, 10, "folders", null, SuggestionScope.MatchedFiles)!;
        Assert.Equal([@"C:\data\old", @"C:\data\other", @"C:\data"], first.Rows.Select(r => r.Path));
        Assert.Equal([500L, 200L, 50L], first.Rows.Select(r => r.Bytes));
        Assert.Equal(0, first.RemainingCount);

        var expanded = service.GetSuggestionRows(result, "iso-review", @"C:\data\old", 0, 1, "folders", null, SuggestionScope.MatchedFiles)!;
        var row = Assert.Single(expanded.Rows);
        Assert.Equal(@"C:\data\old\a.iso", row.Path);
        Assert.Equal(1, expanded.RemainingCount);
        Assert.Equal(100, expanded.RemainingBytes);

        Assert.Null(service.GetSuggestionRows(result, "nope", "", 0, 10, "folders", null, SuggestionScope.MatchedFiles));
        Assert.Null(service.GetSuggestionRows(result, "iso-review", @"C:\data\missing", 0, 10, "folders", null, SuggestionScope.MatchedFiles));
    }

    [Fact]
    public void Rows_FilterScopes()
    {
        var result = BuildTree();
        var service = new ResultsService([FileRule("iso-review")], []);

        var matched = service.GetSuggestionRows(result, "iso-review", "", 0, 10, "folders", 150, SuggestionScope.MatchedFiles)!;
        Assert.Equal([@"C:\data\old", @"C:\data\other"], matched.Rows.Select(r => r.Path));
        Assert.Equal([400L, 200L], matched.Rows.Select(r => r.Bytes));
        Assert.Equal([1, 1], matched.Rows.Select(r => r.FileCount));
        Assert.Equal(2, matched.ShownCount);
        Assert.Equal(4, matched.MatchedCount);

        var total = service.GetSuggestionRows(result, "iso-review", "", 0, 10, "folders", 150, SuggestionScope.FolderTotal)!;
        Assert.Equal([@"C:\data\old", @"C:\data\other"], total.Rows.Select(r => r.Path));
        Assert.Equal(500, total.Rows[0].Bytes);
        Assert.Equal(2, total.Rows[0].FileCount);
        Assert.Equal(200, total.Rows[1].Bytes);

        var files = service.GetSuggestionRows(result, "iso-review", "", 0, 10, "files", 150, SuggestionScope.MatchedFiles)!;
        Assert.Equal([@"C:\data\old\a.iso", @"C:\data\other\c.iso"], files.Rows.Select(r => r.Path));
        Assert.Equal(2, files.ShownCount);
    }

    [Fact]
    public void Rows_FolderSubtreeRules_PassThroughAsFolderRows()
    {
        var result = BuildTree();
        var service = new ResultsService([FolderRule()], []);

        var summaries = service.GetSuggestionSummaries(result)!;
        Assert.Equal("folders", Assert.Single(summaries.Groups).Layout);

        var rows = service.GetSuggestionRows(result, "folders", "", 0, 10, "folders", null, SuggestionScope.MatchedFiles)!;
        var row = Assert.Single(rows.Rows);
        Assert.Equal(@"C:\data\old", row.Path);
        Assert.True(row.IsDirectory);
        Assert.Equal(500, row.Bytes);
        Assert.Equal(2, row.FileCount);
    }

    [Fact]
    public void ResolveAdd_QueuesMatchedFilesOnly_WithRuleRisk_AndAppliesFilter()
    {
        var result = BuildTree();
        var service = new ResultsService([FileRule("iso-review", SuggestionRisk.Risky)], []);

        var items = service.ResolveSuggestionAdd(result, "scan1", "iso-review", @"C:\data\old", null, SuggestionScope.MatchedFiles)!;
        Assert.Equal([@"C:\data\old\a.iso", @"C:\data\old\b.iso"], items.Select(i => i.Path));
        Assert.All(items, i =>
        {
            Assert.False(i.IsDirectory);
            Assert.Equal("risky", i.Risk);
            Assert.Equal("scan1", i.SourceScanId);
        });

        var filtered = service.ResolveSuggestionAdd(result, "scan1", "iso-review", @"C:\data\old", 150, SuggestionScope.MatchedFiles)!;
        var only = Assert.Single(filtered);
        Assert.Equal(@"C:\data\old\a.iso", only.Path);

        // Bucket: only files directly in the scan root.
        var bucket = service.ResolveSuggestionAdd(result, "scan1", "iso-review", Root, null, SuggestionScope.MatchedFiles)!;
        Assert.Equal(@"C:\data\rootfile.iso", Assert.Single(bucket).Path);

        // FolderTotal below the limit queues nothing.
        Assert.Empty(service.ResolveSuggestionAdd(result, "scan1", "iso-review", @"C:\data\old", 9999, SuggestionScope.FolderTotal)!);

        Assert.Null(service.ResolveSuggestionAdd(result, "scan1", "nope", @"C:\data\old", null, SuggestionScope.MatchedFiles));
    }

    [Fact]
    public void ResolveAdd_FolderSubtreeRule_QueuesTheFolderItself()
    {
        var result = BuildTree();
        var service = new ResultsService([FolderRule()], []);

        var items = service.ResolveSuggestionAdd(result, "scan1", "folders", @"C:\data\old", null, SuggestionScope.MatchedFiles)!;
        var item = Assert.Single(items);
        Assert.True(item.IsDirectory);
        Assert.Equal(@"C:\data\old", item.Path);
        Assert.Equal("safe", item.Risk);
    }

    [Fact]
    public void AddSuggestion_Dedupes_AndProtectedReCheckRejects()
    {
        var result = BuildTree();
        var service = new ResultsService([FileRule("iso-review")], []);
        var queuePath = Path.Combine(Path.GetTempPath(), $"ballast-test-{Guid.NewGuid():N}.json");
        try
        {
            var fs = new FakeFs();
            fs.AddDirectory(@"C:\data\old");
            fs.AddFile(@"C:\data\old\a.iso", 400);
            fs.AddFile(@"C:\data\old\b.iso", 100);
            var queue = new QueueService(queuePath, fs, protectedPaths: [@"C:\data\old\b.iso"]);
            var items = service.ResolveSuggestionAdd(result, "scan1", "iso-review", @"C:\data\old", null, SuggestionScope.MatchedFiles)!;

            var first = queue.Add(items);
            Assert.Equal(1, first.Count(o => o.Outcome == "added"));
            Assert.Equal(1, first.Count(o => o.Outcome == "protected"));

            var second = queue.Add(items);
            Assert.Equal(0, second.Count(o => o.Outcome == "added"));
            Assert.Equal(1, second.Count(o => o.Outcome == "duplicate"));
            Assert.Equal(1, second.Count(o => o.Outcome == "protected"));

            var (count, entries) = queue.List();
            Assert.Equal(1, count);
            Assert.Equal(@"C:\data\old\a.iso", entries[0].Path);
            Assert.False(entries[0].IsDirectory);
        }
        finally
        {
            if (File.Exists(queuePath))
            {
                File.Delete(queuePath);
            }
        }
    }

    [Fact]
    public async Task Endpoints_UnknownScanOrInvalidParams_Return404Or400()
    {
        var client = _factory.CreateClient();

        var rowsUnknown = await client.GetAsync("/api/scan/nope/suggestions/rule/rows?path=&offset=0&limit=10&view=folders");
        Assert.Equal(HttpStatusCode.NotFound, rowsUnknown.StatusCode);

        var addUnknown = await client.PostAsJsonAsync("/api/queue/add-suggestion", new
        {
            scanId = "nope",
            ruleId = "rule",
            folderPath = @"C:\x",
        });
        Assert.Equal(HttpStatusCode.NotFound, addUnknown.StatusCode);

        var badView = await client.GetAsync("/api/scan/nope/suggestions/rule/rows?view=banana");
        Assert.Equal(HttpStatusCode.BadRequest, badView.StatusCode);

        var badScope = await client.PostAsJsonAsync("/api/queue/add-suggestion", new
        {
            scanId = "nope",
            ruleId = "rule",
            folderPath = @"C:\x",
            scope = "banana",
        });
        Assert.Equal(HttpStatusCode.BadRequest, badScope.StatusCode);
    }
}
