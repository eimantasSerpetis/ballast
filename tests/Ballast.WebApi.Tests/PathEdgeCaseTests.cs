using System.Net;
using System.Net.Http.Json;
using Ballast.Core.Rules;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 30 path edge cases: unicode, very long paths, Windows trailing-dot/space
/// names and reserved device names survive scan → tree → stats/largest/filter →
/// queue → reveal without crashing or being mangled.
/// </summary>
public sealed class PathEdgeCaseTests
{
    private static CleanupRule TxtRule() => new(
        "qa-txt",
        "qa",
        "QA text files",
        SuggestionRisk.Safe,
        "{count} items, {size}",
        RuleCriteria.Empty(RuleTarget.Files) with { Extensions = ["txt"] });

    [Fact]
    public async Task QuirkyPaths_SurviveScan_Tree_Results_Queue_AndReveal()
    {
        using var host = new HostedBallast(rules: [TxtRule()]);
        const string root = @"C:\data";
        var longDir = new string('d', 150);
        var longFile = new string('f', 150) + ".txt";
        var longPath = $@"{root}\{longDir}\{longFile}";
        var unicodePath = $@"{root}\日本語\café 😀.txt";
        var trailingPath = $@"{root}\trail.\name .txt";
        var spacedDir = $@"{root}\dir ";
        var reservedPath = $@"{root}\NUL\COM1.txt";

        host.Fs.AddDirectory(root);
        host.Fs.AddDirectory($@"{root}\日本語");
        host.Fs.AddFile(unicodePath, 100);
        host.Fs.AddDirectory($@"{root}\trail.");
        host.Fs.AddFile(trailingPath, 200);
        host.Fs.AddDirectory(spacedDir);
        host.Fs.AddFile($@"{spacedDir}\file.txt", 250);
        host.Fs.AddFile($@"{root}\CON", 300);
        host.Fs.AddDirectory($@"{root}\NUL");
        host.Fs.AddFile(reservedPath, 400);
        host.Fs.AddDirectory($@"{root}\{longDir}");
        host.Fs.AddFile(longPath, 500);

        var client = host.Client;
        var scanId = await host.StartAndWait(root);

        var stats = await client.GetFromJsonAsync<Dtos.StatsDto>($"/api/scan/{scanId}/stats");
        Assert.Equal(6, stats!.Files);
        Assert.Equal(5, stats.Folders);
        Assert.Equal(1750, stats.TotalBytes);
        var txt = Assert.Single(stats.TopExtensions, e => e.Extension == "txt");
        Assert.Equal(5, txt.FileCount);

        // Tree paths and lookups work for unicode, trailing-dot/space and long segments.
        var rootChildren = await client.GetFromJsonAsync<Dtos.ChildrenDto>(
            $"/api/tree/children?scanId={scanId}&path=");
        Assert.Contains(rootChildren!.Children, c => c.Name == "日本語");
        Assert.Contains(rootChildren.Children, c => c.Name == "trail.");
        Assert.Contains(rootChildren.Children, c => c.Name == "dir ");
        Assert.Contains(rootChildren.Children, c => c.Name == longDir);
        Assert.Contains(rootChildren.Children, c => c.Name == "CON");

        foreach (var folder in new[] { $@"{root}\日本語", $@"{root}\trail.", spacedDir, $@"{root}\{longDir}" })
        {
            var encoded = Uri.EscapeDataString(folder);
            var level = await client.GetFromJsonAsync<Dtos.ChildrenDto>(
                $"/api/tree/children?scanId={scanId}&path={encoded}");
            Assert.NotNull(level);
            Assert.Single(level!.Children);
            Assert.Equal(folder, level.Path);
        }

        // Results queries keep exact paths and never truncate the long one.
        var largest = await client.GetFromJsonAsync<Dtos.LargestDto>(
            $"/api/scan/{scanId}/largest?kind=file&top=10");
        Assert.Contains(largest!.Rows, r => r.Path == longPath);
        Assert.Contains(largest.Rows, r => r.Path == unicodePath);
        Assert.Contains(largest.Rows, r => r.Path == trailingPath);
        Assert.Contains(largest.Rows, r => r.Path == reservedPath);
        Assert.Equal(longPath, largest.Rows[0].Path);

        var filtered = await client.GetFromJsonAsync<Dtos.FilterResultDto>(
            $"/api/scan/{scanId}/filter?ext=txt");
        Assert.Equal(5, filtered!.MatchedCount);
        Assert.Contains(filtered.Rows, r => r.Path == longPath);
        Assert.Contains(filtered.Rows, r => r.Path == unicodePath);

        // Queue accepts and persists quirky paths verbatim; protected rejection still applies.
        var add = await client.PostAsJsonAsync("/api/queue/add", new[]
        {
            new Dtos.QueueItemDto(unicodePath, false, 100, "review", scanId),
            new Dtos.QueueItemDto(longPath, false, 500, "review", scanId),
            new Dtos.QueueItemDto(trailingPath, false, 200, "review", scanId),
        });
        Assert.Equal(3, (await add.Content.ReadFromJsonAsync<Dtos.QueueAddResultDto>())!.AddedCount);
        var queue = await client.GetFromJsonAsync<Dtos.QueueDto>("/api/queue");
        Assert.Contains(queue!.Entries, e => e.Path == unicodePath);
        Assert.Contains(queue.Entries, e => e.Path == longPath);
        Assert.Contains(queue.Entries, e => e.Path == trailingPath);

        // Reveal works for existing unicode/long/trailing paths; a nonexistent reserved name is 404.
        foreach (var path in new[] { unicodePath, longPath, trailingPath })
        {
            var reveal = await client.PostAsJsonAsync("/api/shell/reveal", new { path });
            Assert.Equal(HttpStatusCode.NoContent, reveal.StatusCode);
        }

        Assert.Equal([unicodePath, longPath, trailingPath], host.Platform.RevealRequests);
        var missingReserved = await client.PostAsJsonAsync("/api/shell/reveal", new { path = @"C:\data\COM9" });
        Assert.Equal(HttpStatusCode.NotFound, missingReserved.StatusCode);
    }

    [Fact]
    public async Task Suggestions_HandleUnicodeAndLongPaths_WithoutThrowing()
    {
        using var host = new HostedBallast(rules: [TxtRule()]);
        const string root = @"C:\data";
        var longDir = new string('x', 120);
        var unicodePath = $@"{root}\日本語\café 😀.txt";
        var longPath = $@"{root}\{longDir}\{new string('y', 120)}.txt";

        host.Fs.AddDirectory(root);
        host.Fs.AddDirectory($@"{root}\日本語");
        host.Fs.AddFile(unicodePath, 100);
        host.Fs.AddDirectory($@"{root}\{longDir}");
        host.Fs.AddFile(longPath, 200);
        var client = host.Client;
        var scanId = await host.StartAndWait(root);

        var summaries = await client.GetFromJsonAsync<Dtos.SuggestionSummariesDto>($"/api/scan/{scanId}/suggestions");
        var group = Assert.Single(summaries!.Groups);
        Assert.Equal(2, group.ItemCount);
        Assert.Equal(300, group.TotalBytes);

        var files = await client.GetFromJsonAsync<Dtos.SuggestionRowsDto>(
            $"/api/scan/{scanId}/suggestions/qa-txt/rows?view=files&scope=matchedFiles");
        Assert.Equal([longPath, unicodePath], files!.Rows.Select(r => r.Path));

        var add = await client.PostAsJsonAsync("/api/queue/add-suggestion", new
        {
            scanId,
            ruleId = "qa-txt",
            folderPath = $@"{root}\日本語",
            scope = "matchedFiles",
        });
        var added = await add.Content.ReadFromJsonAsync<Dtos.QueueAddResultDto>();
        Assert.Equal(1, added!.AddedCount);
        Assert.Equal(unicodePath, Assert.Single(added.Outcomes).Path);
    }

    [Fact]
    public async Task ExplorerApi_HandlesMissing_DriveRoot_Empty_AndMixedLockedRows()
    {
        using var host = new HostedBallast();
        host.Fs.AddFile(@"C:\a.txt", 10);
        host.Fs.AddDirectory(@"C:\empty");
        host.Fs.AddDirectory(@"C:\data");
        host.Fs.AddFile(@"C:\data\ok.txt", 50);
        host.Fs.AddDirectory(@"C:\data\sub");
        host.Fs.AddAccessDeniedDirectory(@"C:\data\locked");
        var client = host.Client;

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/explorer/list?path=" + Uri.EscapeDataString(@"C:\missing"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/explorer/list")).StatusCode);

        var root = await client.GetFromJsonAsync<Dtos.ExplorerListDto>("/api/explorer/list?path=" + Uri.EscapeDataString(@"C:\"));
        Assert.False(root!.AccessDenied);
        Assert.Equal((1, 2, 10L), (root.Stats.FileCount, root.Stats.FolderCount, root.Stats.TotalSize));
        Assert.Contains(root.Rows, r => r.Name == "a.txt" && !r.IsDir && r.Size == 10);
        Assert.Contains(root.Rows, r => r.Name == "empty" && r.IsDir);

        var empty = await client.GetFromJsonAsync<Dtos.ExplorerListDto>("/api/explorer/list?path=" + Uri.EscapeDataString(@"C:\empty"));
        Assert.False(empty!.AccessDenied);
        Assert.Empty(empty.Rows);
        Assert.Equal((0, 0, 0L), (empty.Stats.FileCount, empty.Stats.FolderCount, empty.Stats.TotalSize));

        var mixed = await client.GetFromJsonAsync<Dtos.ExplorerListDto>("/api/explorer/list?path=" + Uri.EscapeDataString(@"C:\data"));
        Assert.Equal((1, 2, 50L), (mixed!.Stats.FileCount, mixed.Stats.FolderCount, mixed.Stats.TotalSize));
        var locked = mixed.Rows.Single(r => r.Name == "locked");
        Assert.True(locked.AccessDenied);
        Assert.True(locked.IsDir);
        Assert.Equal(0, locked.Size);
        Assert.Equal(default, locked.ModifiedUtc);
        var ok = mixed.Rows.Single(r => r.Name == "ok.txt");
        Assert.False(ok.AccessDenied);
        Assert.Equal(50, ok.Size);
        Assert.False(mixed.Rows.Single(r => r.Name == "sub").AccessDenied);

        var lockedTarget = await client.GetFromJsonAsync<Dtos.ExplorerListDto>(
            "/api/explorer/list?path=" + Uri.EscapeDataString(@"C:\data\locked"));
        Assert.True(lockedTarget!.AccessDenied);
        Assert.Empty(lockedTarget.Rows);
        Assert.Equal(0, lockedTarget.Stats.TotalSize);
    }
}
