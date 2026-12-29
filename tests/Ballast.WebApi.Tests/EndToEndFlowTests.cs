using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ballast.Core.Cleanup;
using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Ballast.WebApi;
using Xunit;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 30 hosted end-to-end flow (Brief §6 safety chain): scan → tree/stats/largest/
/// filter/suggestions → grouped rows/filter scopes → queue add (matched files only,
/// dedupe, protected rejection) → dry-run review (quota permanent gate) → guarded trash
/// delete → undo → permanent delete → action-log tail — all over the fake filesystem.
/// </summary>
public sealed class EndToEndFlowTests
{
    private const string Root = @"C:\data";
    private const long QuotaCapacity = 100_000;

    private static CleanupRule IsoRule() => new(
        "qa-iso",
        "qa",
        "QA ISO files",
        SuggestionRisk.Review,
        "{count} items, {size}",
        RuleCriteria.Empty(RuleTarget.Files) with { Extensions = ["iso"] });

    private static (HostedBallast Host, long OldBytes, long OtherBytes, long BigBytes) Setup()
    {
        var host = new HostedBallast(rules: [IsoRule()], protectedPaths: [@"C:\Windows"]);
        host.Platform.QuotaForVolume = root => new TrashQuota(root, QuotaCapacity, 0);

        host.Fs.AddDirectory(Root);
        host.Fs.AddDirectory($@"{Root}\old");
        host.Fs.AddDirectory($@"{Root}\other");
        host.Fs.AddDirectory($@"{Root}\big");
        long oldBytes = 0;
        for (var i = 0; i < 50; i++)
        {
            var size = 1000 + i;
            host.Fs.AddFile($@"{Root}\old\f{i:00}.iso", size);
            oldBytes += size;
        }

        long otherBytes = 0;
        for (var i = 0; i < 5; i++)
        {
            var size = 5000 + (i * 1000);
            host.Fs.AddFile($@"{Root}\other\g{i:00}.iso", size);
            otherBytes += size;
        }

        const long bigBytes = 200_000;
        host.Fs.AddFile($@"{Root}\big\large.iso", bigBytes);
        return (host, oldBytes, otherBytes, bigBytes);
    }

    [Fact]
    public async Task FullFlow_Scan_Results_Suggestions_Queue_DryRun_Delete_Undo_Log()
    {
        var (host, oldBytes, otherBytes, bigBytes) = Setup();
        using var _ = host;
        var client = host.Client;

        // 1. Scan over the fake filesystem; SSE stream terminates with the done event.
        var started = await client.PostAsJsonAsync("/api/scan", new { path = Root });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var scanId = (await started.Content.ReadFromJsonAsync<Dtos.StartScanResponseDto>())!.ScanId;
        var stream = await host.WaitForProgressDone(scanId);
        Assert.Contains("event: done", stream, StringComparison.Ordinal);
        Assert.Contains("\"status\":\"completed\"", stream, StringComparison.Ordinal);

        // 2. Tree / stats / largest / filter.
        var tree = await client.GetFromJsonAsync<Dtos.ChildrenDto>($"/api/tree/children?scanId={scanId}&path=");
        Assert.NotNull(tree);
        Assert.Equal([@"C:\data\big", @"C:\data\old", @"C:\data\other"], tree!.Children.Select(c => c.Path));
        Assert.True(tree.Children[0].IsDirectory);
        Assert.Equal(bigBytes, tree.Children[0].TotalSize);

        var stats = await client.GetFromJsonAsync<Dtos.StatsDto>($"/api/scan/{scanId}/stats");
        Assert.NotNull(stats);
        Assert.Equal(56, stats!.Files);
        Assert.Equal(3, stats.Folders);
        Assert.Equal(oldBytes + otherBytes + bigBytes, stats.TotalBytes);
        var iso = Assert.Single(stats.TopExtensions, e => e.Extension == "iso");
        Assert.Equal(56, iso.FileCount);

        var largest = await client.GetFromJsonAsync<Dtos.LargestDto>($"/api/scan/{scanId}/largest?kind=file&top=5");
        Assert.NotNull(largest);
        Assert.Equal(56, largest!.MatchedCount);
        Assert.Equal(@"C:\data\big\large.iso", largest.Rows[0].Path);
        Assert.Equal(bigBytes, largest.Rows[0].Size);

        var filtered = await client.GetFromJsonAsync<Dtos.FilterResultDto>(
            $"/api/scan/{scanId}/filter?ext=iso&minSize=200000");
        Assert.NotNull(filtered);
        Assert.Equal(1, filtered!.MatchedCount);
        Assert.Equal(@"C:\data\big\large.iso", Assert.Single(filtered.Rows).Path);

        // 3. Suggestions summaries + grouped rows + both filter scopes + files view.
        var summaries = await client.GetFromJsonAsync<Dtos.SuggestionSummariesDto>($"/api/scan/{scanId}/suggestions");
        var group = Assert.Single(summaries!.Groups);
        Assert.Equal("qa-iso", group.RuleId);
        Assert.Equal(56, group.ItemCount);
        Assert.Equal(oldBytes + otherBytes + bigBytes, group.TotalBytes);
        Assert.Equal("files", group.Layout);

        var folders = await client.GetFromJsonAsync<Dtos.SuggestionRowsDto>(
            $"/api/scan/{scanId}/suggestions/qa-iso/rows?view=folders");
        Assert.Equal(
            [@"C:\data\big", @"C:\data\old", @"C:\data\other"],
            folders!.Rows.Select(r => r.Path));
        Assert.Equal(56, folders.MatchedCount);

        var matchedScope = await client.GetFromJsonAsync<Dtos.SuggestionRowsDto>(
            $"/api/scan/{scanId}/suggestions/qa-iso/rows?view=folders&minBytes=20000&scope=matchedFiles");
        Assert.Equal([@"C:\data\big"], matchedScope!.Rows.Select(r => r.Path));
        Assert.Equal([bigBytes], matchedScope.Rows.Select(r => r.Bytes));
        Assert.Equal(1, matchedScope.ShownCount);
        Assert.Equal(56, matchedScope.MatchedCount);

        var totalScope = await client.GetFromJsonAsync<Dtos.SuggestionRowsDto>(
            $"/api/scan/{scanId}/suggestions/qa-iso/rows?view=folders&minBytes=20000&scope=folderTotal");
        Assert.Equal(
            [@"C:\data\big", @"C:\data\old", @"C:\data\other"],
            totalScope!.Rows.Select(r => r.Path));
        Assert.Equal([bigBytes, oldBytes, otherBytes], totalScope.Rows.Select(r => r.Bytes));
        Assert.Equal(56, totalScope.ShownCount);
        Assert.Equal(oldBytes + otherBytes + bigBytes, totalScope.ShownBytes);

        var filesView = await client.GetFromJsonAsync<Dtos.SuggestionRowsDto>(
            $"/api/scan/{scanId}/suggestions/qa-iso/rows?view=files&minBytes=20000");
        Assert.Equal([@"C:\data\big\large.iso"], filesView!.Rows.Select(r => r.Path));

        // 4. Queue add-suggestion: filter applies, folder itself never queued, dedupe on repeat.
        var firstAdd = await client.PostAsJsonAsync("/api/queue/add-suggestion", new
        {
            scanId,
            ruleId = "qa-iso",
            folderPath = $@"{Root}\old",
            minBytes = 1045,
            scope = "matchedFiles",
        });
        var firstOutcomes = await firstAdd.Content.ReadFromJsonAsync<Dtos.QueueAddResultDto>();
        Assert.Equal(5, firstOutcomes!.AddedCount);
        Assert.All(firstOutcomes.Outcomes, o => Assert.Equal("added", o.Outcome));

        var secondAdd = await client.PostAsJsonAsync("/api/queue/add-suggestion", new
        {
            scanId,
            ruleId = "qa-iso",
            folderPath = $@"{Root}\old",
            scope = "matchedFiles",
        });
        var secondOutcomes = await secondAdd.Content.ReadFromJsonAsync<Dtos.QueueAddResultDto>();
        Assert.Equal(45, secondOutcomes!.AddedCount);
        Assert.Equal(5, secondOutcomes.Outcomes.Count(o => o.Outcome == "duplicate"));

        var queue = await client.GetFromJsonAsync<Dtos.QueueDto>("/api/queue");
        Assert.Equal(50, queue!.Count);
        Assert.All(queue.Entries, e => Assert.False(e.IsDirectory));
        Assert.All(queue.Entries, e => Assert.StartsWith($@"{Root}\old\", e.Path, StringComparison.OrdinalIgnoreCase));
        Assert.All(queue.Entries, e => Assert.Equal("review", e.Risk));

        // Protected path is rejected at queue add (Brief §6) and never queued.
        var protectedAdd = await client.PostAsJsonAsync("/api/queue/add", new[]
        {
            new Dtos.QueueItemDto(@"C:\Windows", false, 1, "safe", scanId),
        });
        var protectedOutcome = await protectedAdd.Content.ReadFromJsonAsync<Dtos.QueueAddResultDto>();
        Assert.Equal(0, protectedOutcome!.AddedCount);
        Assert.Equal("protected", Assert.Single(protectedOutcome.Outcomes).Outcome);

        // Add the oversized file manually (manual rows queue as review/safe risk as supplied).
        var bigAdd = await client.PostAsJsonAsync("/api/queue/add", new[]
        {
            new Dtos.QueueItemDto($@"{Root}\big\large.iso", false, bigBytes, "safe", scanId),
        });
        Assert.Equal(1, (await bigAdd.Content.ReadFromJsonAsync<Dtos.QueueAddResultDto>())!.AddedCount);
        Assert.Equal(51, (await client.GetFromJsonAsync<Dtos.QueueDto>("/api/queue"))!.Count);

        // 5. Dry-run review: risk totals, quota permanent gate, no missing.
        var dryRun = await client.PostAsync("/api/queue/dry-run", null);
        var review = await dryRun.Content.ReadFromJsonAsync<Dtos.QueueDryRunDto>();
        Assert.Equal(51, review!.Totals.TotalCount);
        Assert.Equal(oldBytes + bigBytes, review.Totals.TotalBytes);
        Assert.Equal((1, bigBytes), (review.Totals.SafeCount, review.Totals.SafeBytes));
        Assert.Equal((50, oldBytes), (review.Totals.ReviewCount, review.Totals.ReviewBytes));
        var gated = Assert.Single(review.PermanentItems);
        Assert.Equal($@"{Root}\big\large.iso", gated.Path);
        Assert.Contains("recycle-bin capacity", gated.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(50, review.TrashItems.Count);
        Assert.Empty(review.MissingItems);

        // 6. Guarded trash delete: gated item stays queued, rest recycled and undoable.
        using (var trashDelete = host.ConfirmedPost("/api/queue/delete-all", new { confirmed = true, permanent = false }, host.Token))
        {
            var response = await client.SendAsync(trashDelete);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = await response.Content.ReadFromJsonAsync<Dtos.QueueDeleteResultDto>();
            Assert.Equal(oldBytes, result!.FreedBytes);
            Assert.True(result.CanUndo);
            Assert.Equal(50, result.Results.Count(r => r.Status == "recycled"));
            var gatedRow = Assert.Single(result.Results, r => r.Status == "failed");
            Assert.Equal($@"{Root}\big\large.iso", gatedRow.Path);
            Assert.Contains("permanent", gatedRow.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(50, host.Platform.TrashedPaths.Count);
            Assert.Empty(host.Platform.PermanentDeletes);
        }

        var afterTrash = await client.GetFromJsonAsync<Dtos.QueueDto>("/api/queue");
        Assert.Equal([$@"{Root}\big\large.iso"], afterTrash!.Entries.Select(e => e.Path));

        // 7. Undo restores the last batch and never re-queues restored items.
        using (var undoRequest = host.ConfirmedPost("/api/queue/undo", new { confirmed = true }, host.Token))
        {
            var response = await client.SendAsync(undoRequest);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var undo = await response.Content.ReadFromJsonAsync<Dtos.QueueDeleteResultDto>();
            Assert.Equal(50, undo!.Results.Count(r => r.Status == "restored"));
            Assert.Equal(50, host.Platform.RestoreRequests.Count);
            Assert.False(undo.CanUndo);
        }

        Assert.Equal(1, (await client.GetFromJsonAsync<Dtos.QueueDto>("/api/queue"))!.Count);

        // 8. Explicit permanent delete clears the gated item.
        using (var permanentDelete = host.ConfirmedPost("/api/queue/delete-all", new { confirmed = true, permanent = true }, host.Token))
        {
            var response = await client.SendAsync(permanentDelete);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = await response.Content.ReadFromJsonAsync<Dtos.QueueDeleteResultDto>();
            Assert.Equal(bigBytes, result!.FreedBytes);
            Assert.False(result.CanUndo);
            Assert.Equal("permanent", Assert.Single(result.Results).Status);
            Assert.Equal([$@"{Root}\big\large.iso"], host.Platform.PermanentDeletes);
        }

        Assert.Equal(0, (await client.GetFromJsonAsync<Dtos.QueueDto>("/api/queue"))!.Count);

        // 9. Action-log tail records every attempt type (trash, restore, permanent).
        var log = await client.GetFromJsonAsync<Dtos.QueueLogEntryDto[]>("/api/queue/log?tail=500");
        Assert.NotNull(log);
        Assert.Equal(50, log!.Count(e => e.Method == ActionLogEntry.TrashMethod && e.Success));
        Assert.Equal(50, log.Count(e => e.Method == ActionLogEntry.RestoreMethod && e.Success));
        Assert.Equal(1, log.Count(e => e.Method == ActionLogEntry.PermanentMethod && e.Success));
        Assert.All(log, e => Assert.True(e.Success));
        Assert.Contains(log, e => e.Method == ActionLogEntry.TrashMethod && e.TrashDestination is not null);

        // 10. Confirm guard still protects every destructive route end-to-end.
        using var unguarded = await client.PostAsJsonAsync("/api/queue/undo", new { confirmed = true });
        Assert.Equal(HttpStatusCode.BadRequest, unguarded.StatusCode);
    }

    [Fact]
    public async Task DryRun_Reports_MissingEntries_And_BatchContinues_OverHttp()
    {
        var (host, _, _, _) = Setup();
        using var _ = host;
        var client = host.Client;
        var scanId = await host.StartAndWait(Root);

        var add = await client.PostAsJsonAsync("/api/queue/add-suggestion", new
        {
            scanId,
            ruleId = "qa-iso",
            folderPath = $@"{Root}\old",
            minBytes = 1048,
            scope = "matchedFiles",
        });
        Assert.Equal(2, (await add.Content.ReadFromJsonAsync<Dtos.QueueAddResultDto>())!.AddedCount);

        var vanished = $@"{Root}\old\f49.iso";
        host.Fs.RemoveFile(vanished);

        var review = await (await client.PostAsync("/api/queue/dry-run", null))
            .Content.ReadFromJsonAsync<Dtos.QueueDryRunDto>();
        Assert.Equal(2, review!.Totals.TotalCount);
        Assert.Equal([vanished], review.MissingItems.Select(i => i.Path));
        Assert.Single(review.TrashItems);

        using var deleteRequest = host.ConfirmedPost("/api/queue/delete-all", new { confirmed = true, permanent = false }, host.Token);
        var result = await (await client.SendAsync(deleteRequest))
            .Content.ReadFromJsonAsync<Dtos.QueueDeleteResultDto>();
        Assert.Equal("missing", Assert.Single(result!.Results, r => r.Path == vanished).Status);
        Assert.Equal("recycled", Assert.Single(result.Results, r => r.Status == "recycled").Status);
        // Missing entry stays queued; the recycled one left the queue.
        var queue = await client.GetFromJsonAsync<Dtos.QueueDto>("/api/queue");
        Assert.Equal([vanished], queue!.Entries.Select(e => e.Path));
    }
}
