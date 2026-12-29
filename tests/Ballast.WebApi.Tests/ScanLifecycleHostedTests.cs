using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ballast.Core.FileSystem;
using Ballast.Core.Scanning;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 30 scan-lifecycle edge cases over the hosted API: cancel mid-scan then rescan
/// the same target, 409 while running, SSE disconnect mid-scan (streaming must not be
/// buffered and the scan must finish), and retention eviction racing active queries.
/// </summary>
public sealed class ScanLifecycleHostedTests
{
    private static ScanResult BuildResult(string path, bool cancelled = false)
    {
        var fs = new FakeFs();
        fs.AddDirectory(path);
        fs.AddFile($@"{path}\f.bin", 1234);
        var result = Scanner.Scan(fs, path);
        return new ScanResult
        {
            Root = result.Root,
            Errors = result.Errors,
            Statistics = result.Statistics,
            Cancelled = cancelled,
        };
    }

    [Fact]
    public async Task CancelMidScan_ThenRescanSameTarget_Succeeds_AndSecondStartIs409()
    {
        using var started = new ManualResetEventSlim(false);
        var calls = 0;
        using var host = new HostedBallast(runner: (path, _, ct) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                started.Set();
                while (!ct.IsCancellationRequested)
                {
                    Thread.Sleep(5);
                }

                return BuildResult(path, cancelled: true);
            }

            return BuildResult(path);
        });
        var client = host.Client;

        var first = await client.PostAsJsonAsync("/api/scan", new { path = @"C:\data" });
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        var firstId = (await first.Content.ReadFromJsonAsync<Dtos.StartScanResponseDto>())!.ScanId;
        Assert.True(started.Wait(TimeSpan.FromSeconds(5)));

        // A second start while the first scan is running is refused with 409.
        var busy = await client.PostAsJsonAsync("/api/scan", new { path = @"C:\other" });
        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);

        // Cancel the active scan; the lifecycle returns 204 and the session ends cancelled.
        var cancel = await client.PostAsync($"/api/scan/{firstId}/cancel", null);
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        await host.WaitForTerminal(firstId);
        var sessions = await client.GetFromJsonAsync<Dtos.SessionDto[]>("/api/sessions");
        Assert.Equal("cancelled", sessions!.Single(s => s.ScanId == firstId).Status);

        // Cancelling an already-terminal scan is a conflict, not a silent success.
        var cancelAgain = await client.PostAsync($"/api/scan/{firstId}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, cancelAgain.StatusCode);

        // Rescan the very same target: a new session starts and completes.
        var second = await client.PostAsJsonAsync("/api/scan", new { path = @"C:\data" });
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        var secondId = (await second.Content.ReadFromJsonAsync<Dtos.StartScanResponseDto>())!.ScanId;
        Assert.NotEqual(firstId, secondId);
        await host.WaitForTerminal(secondId);

        var stats = await client.GetFromJsonAsync<Dtos.StatsDto>($"/api/scan/{secondId}/stats");
        Assert.Equal(1, stats!.Files);
        Assert.Equal(1234, stats.TotalBytes);
    }

    [Fact]
    public async Task SseDisconnectMidScan_DoesNotBufferProgress_AndScanContinuesToCompletion()
    {
        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        using var host = new HostedBallast(runner: (path, progress, _) =>
        {
            progress.Report(new ScanProgress(3, 300, 1, 1, 0, path));
            started.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return BuildResult(path);
        });
        var client = host.Client;

        var start = await client.PostAsJsonAsync("/api/scan", new { path = @"C:\data" });
        var scanId = (await start.Content.ReadFromJsonAsync<Dtos.StartScanResponseDto>())!.ScanId;
        Assert.True(started.Wait(TimeSpan.FromSeconds(5)));

        // Open the SSE stream and read one live progress event BEFORE the scan finishes;
        // buffering the SSE response would hang here until release.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/scan/{scanId}/progress");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("text/event-stream", response.Content.Headers.ContentType!.MediaType);

        await using (var stream = await response.Content.ReadAsStreamAsync())
        using (var reader = new StreamReader(stream))
        {
            var sawProgress = false;
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                var line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
                if (line is null)
                {
                    break;
                }

                if (line.StartsWith("event: progress", StringComparison.Ordinal))
                {
                    sawProgress = true;
                    break;
                }
            }

            Assert.True(sawProgress, "expected a live progress event while the scan was still running");
            // Dispose the request/response while running = client disconnect mid-scan.
        }

        release.Set();
        await host.WaitForTerminal(scanId);
        var sessions = await client.GetFromJsonAsync<Dtos.SessionDto[]>("/api/sessions");
        var session = sessions!.Single(s => s.ScanId == scanId);
        Assert.Equal("completed", session.Status);
        Assert.Equal(1234, session.Bytes);

        // A late subscriber still gets the terminal done event.
        var late = await host.WaitForProgressDone(scanId);
        Assert.Contains("event: done", late, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetentionEvictsOldestTree_DuringActiveQueries_Without500OrNullPayloads()
    {
        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        HostedBallast? hostRef = null;
        using var host = new HostedBallast(runner: (path, progress, ct) =>
        {
            if (path == @"C:\last")
            {
                started.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            }

            return Scanner.Scan(hostRef!.Fs, path, ScannerOptions.Default, progress, ct);
        });
        hostRef = host;
        var client = host.Client;

        var ids = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var path = $@"C:\scan{i}";
            host.Fs.AddDirectory(path);
            host.Fs.AddFile($@"{path}\f.bin", 100 + i);
            ids.Add(await host.StartAndWait(path));
        }

        // Before eviction every retained tree is queryable.
        foreach (var id in ids)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/scan/{id}/stats")).StatusCode);
        }

        host.Fs.AddDirectory(@"C:\last");
        host.Fs.AddFile(@"C:\last\f.bin", 999);
        var lastStart = await client.PostAsJsonAsync("/api/scan", new { path = @"C:\last" });
        var lastId = (await lastStart.Content.ReadFromJsonAsync<Dtos.StartScanResponseDto>())!.ScanId;
        Assert.True(started.Wait(TimeSpan.FromSeconds(5)));

        // Hammer the oldest session's endpoints while the 4th scan finishes and eviction runs.
        var queries = new List<Task>();
        for (var i = 0; i < 30; i++)
        {
            var oldId = ids[0];
            queries.Add(Task.Run(async () =>
            {
                foreach (var route in new[]
                {
                    $"/api/scan/{oldId}/stats",
                    $"/api/scan/{oldId}/largest?kind=file&top=5",
                    $"/api/scan/{oldId}/filter?ext=bin",
                    $"/api/scan/{oldId}/suggestions",
                    $"/api/tree/children?scanId={oldId}&path=",
                    $"/api/scan/{oldId}/suggestions/nope/rows?view=folders",
                })
                {
                    using var response = await client.GetAsync(route);
                    Assert.True(
                        response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound,
                        $"{route} -> {(int)response.StatusCode}");
                    if (response.StatusCode == HttpStatusCode.OK)
                    {
                        var body = await response.Content.ReadAsStringAsync();
                        Assert.NotEqual("null", body.Trim());
                        using var doc = JsonDocument.Parse(body);
                        Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
                    }
                }
            }));
        }

        release.Set();
        await host.WaitForTerminal(lastId);
        await Task.WhenAll(queries);

        // Oldest tree evicted; metadata still addressable; newer trees retained.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/scan/{ids[0]}/stats")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/scan/{ids[1]}/stats")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/scan/{lastId}/stats")).StatusCode);

        var sessions = await client.GetFromJsonAsync<Dtos.SessionDto[]>("/api/sessions");
        Assert.False(sessions!.Single(s => s.ScanId == ids[0]).HasTree);
        Assert.True(sessions!.Single(s => s.ScanId == lastId).HasTree);
    }

    [Fact]
    public async Task SlowScan_ExplorerList_CancelAnd409_StayResponsive()
    {
        var scanFs = new FakeFs();
        scanFs.AddDirectory(@"C:\slow");
        scanFs.AddFile(@"C:\slow\a.bin", 10);
        for (var i = 0; i < 1000; i++)
        {
            var dir = $@"C:\slow\d{i:0000}";
            scanFs.AddDirectory(dir);
            scanFs.AddFile($@"{dir}\f.bin", i + 1);
        }

        scanFs.AddDirectory(@"C:\slow\hold");
        scanFs.AddFile(@"C:\slow\hold\b.bin", 20);
        using var slowFs = new SlowFileSystem(scanFs);

        using var host = new HostedBallast(runner: (path, progress, ct) =>
            Scanner.Scan(slowFs, path, ScannerOptions.Default, progress, ct));
        host.Fs.AddDirectory(@"C:\data");
        host.Fs.AddFile(@"C:\data\visible.txt", 42);
        var client = host.Client;

        var start = await client.PostAsJsonAsync("/api/scan", new { path = @"C:\slow" });
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var scanId = (await start.Content.ReadFromJsonAsync<Dtos.StartScanResponseDto>())!.ScanId;
        Assert.True(slowFs.HoldStarted.Wait(TimeSpan.FromSeconds(5)), "scan never reached the held directory");

        var listWatch = Stopwatch.StartNew();
        var list = await client.GetAsync("/api/explorer/list?path=" + Uri.EscapeDataString(@"C:\data"));
        listWatch.Stop();
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.True(listWatch.Elapsed < TimeSpan.FromSeconds(1), $"explorer list took {listWatch.Elapsed}");

        var busyWatch = Stopwatch.StartNew();
        var busy = await client.PostAsJsonAsync("/api/scan", new { path = @"C:\data" });
        busyWatch.Stop();
        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        Assert.True(busyWatch.Elapsed < TimeSpan.FromSeconds(1), $"second start took {busyWatch.Elapsed}");

        var cancelWatch = Stopwatch.StartNew();
        var cancel = await client.PostAsync($"/api/scan/{scanId}/cancel", null);
        cancelWatch.Stop();
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        Assert.True(cancelWatch.Elapsed < TimeSpan.FromSeconds(1), $"cancel took {cancelWatch.Elapsed}");

        slowFs.Release.Set();
        await host.WaitForTerminal(scanId);
        var sessions = await client.GetFromJsonAsync<Dtos.SessionDto[]>("/api/sessions");
        Assert.Equal("cancelled", sessions!.Single(s => s.ScanId == scanId).Status);
    }

    private sealed class SlowFileSystem(FakeFs inner) : IFileSystem, IDisposable
    {
        public ManualResetEventSlim HoldStarted { get; } = new(false);
        public ManualResetEventSlim Release { get; } = new(false);

        public bool DirectoryExists(string path) => inner.DirectoryExists(path);

        public bool FileExists(string path) => inner.FileExists(path);

        public DirectoryReadResult ReadDirectory(string path)
        {
            if (string.Equals(path, @"C:\slow\hold", StringComparison.OrdinalIgnoreCase))
            {
                HoldStarted.Set();
                Release.Wait(TimeSpan.FromSeconds(10));
            }

            return inner.ReadDirectory(path);
        }

        public void Dispose()
        {
            HoldStarted.Dispose();
            Release.Dispose();
        }
    }

    [Fact]
    public async Task Sessions_ExposeScanErrors_ForReopenedHistoryHeader()
    {
        using var host = new HostedBallast();
        host.Fs.AddDirectory(@"C:\data");
        host.Fs.AddAccessDeniedDirectory(@"C:\data\locked");
        var scanId = await host.StartAndWait(@"C:\data");
        var sessions = await host.Client.GetFromJsonAsync<Dtos.SessionDto[]>("/api/sessions");
        Assert.Equal(1, sessions!.Single(s => s.ScanId == scanId).Errors);
        Assert.Equal(1, host.ScanHost.GetSummary(scanId)!.Errors);
    }
}
