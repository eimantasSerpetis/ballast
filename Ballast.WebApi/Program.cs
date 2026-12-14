using System.Net;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Ballast.Core.FileSystem;
using Ballast.Core.Rules;
using Ballast.Core.Scanning;
using Ballast.Core.Settings;
using Ballast.Platform;
using Ballast.WebApi;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.FileProviders;

const int port = 5155;

var builder = WebApplication.CreateBuilder(args);

// Loopback only (decision 51 browser mode): bind 127.0.0.1 explicitly via Kestrel so no
// URL configuration can expose the API to the network.
builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port));

var store = new SettingsStore(BallastPaths.SettingsPath);
var history = new HistoryStore(BallastPaths.HistoryPath);
var scanHost = new ScanHost(
    (path, progress, cancellationToken) => Scanner.Scan(
        RealFileSystem.Instance,
        path,
        ScannerOptions.Default,
        progress,
        cancellationToken),
    recordRecent: path =>
    {
        // Started scans become recent targets (decision 47), persisted best-effort like the App.
        try
        {
            store.Save(store.Load().WithRecentTarget(path));
        }
        catch
        {
            // settings persistence must never break a scan
        }
    },
    onFinished: session =>
    {
        // Scan history (decision 58): metadata only, appended at completion and cancel.
        if (session.Status is ScanStatus.Completed or ScanStatus.Cancelled)
        {
            history.Append(new HistoryEntry(
                session.Target,
                session.StartedUtc,
                (long)session.Duration.TotalMilliseconds,
                session.Status.ToString().ToLowerInvariant(),
                session.Files,
                session.Folders,
                session.Bytes));
        }
    });

builder.Services.AddSingleton(scanHost);
builder.Services.AddSingleton(new TargetsService(PlatformServices.Instance, store, history));
builder.Services.AddSingleton(new TreeService(PlatformServices.Instance.GetProtectedPaths()));
builder.Services.AddSingleton(new ExplorerService(RealFileSystem.Instance));
builder.Services.AddSingleton(new ResultsService(
    RuleSetLoader.LoadEmbedded(), PlatformServices.Instance.GetProtectedPaths()));

// Cross-scan cleanup queue (slice 23): persists to %LOCALAPPDATA%\Ballast\queue.json,
// survives restarts, protected paths rejected server-side (Brief §6).
builder.Services.AddSingleton(new QueueService(
    BallastPaths.QueuePath, RealFileSystem.Instance, PlatformServices.Instance.GetProtectedPaths()));

var app = builder.Build();

// Serve the built React app (web/dist). `dotnet build` never invokes npm; if the bundle
// is missing the API still runs and says so.
var distDir = new[]
    {
        Path.Combine(app.Environment.ContentRootPath, "..", "web", "dist"),
        Path.Combine(Environment.CurrentDirectory, "web", "dist"),
    }
    .FirstOrDefault(Directory.Exists);

if (distDir is not null)
{
    // UseDefaultFiles must be told about the dist provider explicitly — the parameterless
    // overload looks in the environment web root (wwwroot), which doesn't exist here.
    var provider = new PhysicalFileProvider(distDir);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = provider });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = provider });
}
else
{
    Console.WriteLine("web/dist not found — run 'npm run build' in web/ to serve the UI; the API works regardless.");
}

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

app.MapGet("/api/targets", (TargetsService targets) => Results.Json(targets.Get()));

app.MapGet("/api/sessions", (ScanHost host) =>
    Results.Json(host.Store.ListFinished()
        .Select(s => new Dtos.SessionDto(
            s.Id,
            s.Target,
            s.Status.ToString().ToLowerInvariant(),
            s.Files,
            s.Folders,
            s.Bytes,
            s.Duration.TotalSeconds,
            HasTree: s.Result is not null))
        .ToList()));

app.MapPost("/api/scan", (Dtos.StartScanRequest request, ScanHost host) =>
{
    if (string.IsNullOrWhiteSpace(request.Path))
    {
        return Results.BadRequest(new { error = "path is required" });
    }

    var session = host.TryStart(request.Path);
    return session is null
        ? Results.Conflict(new { error = "a scan is already running" })
        : Results.Json(new Dtos.StartScanResponseDto(session.Id), statusCode: StatusCodes.Status202Accepted);
});

app.MapGet("/api/scan/{id}/progress", (string id, ScanHost host, CancellationToken requestAborted) =>
    host.Get(id) is null
        ? Results.NotFound(new { error = "unknown scan id" })
        : TypedResults.ServerSentEvents(StreamProgress(host, id, requestAborted)));

app.MapPost("/api/scan/{id}/cancel", (string id, ScanHost host) =>
{
    if (host.Get(id) is null)
    {
        return Results.NotFound(new { error = "unknown scan id" });
    }

    return host.Cancel(id)
        ? Results.NoContent()
        : Results.Conflict(new { error = "scan is not running" });
});

app.MapGet("/api/tree/children", (string? scanId, string? path, ScanHost host, TreeService tree) =>
{
    if (string.IsNullOrWhiteSpace(scanId))
    {
        return Results.BadRequest(new { error = "scanId is required" });
    }

    var session = host.Get(scanId);
    if (session is null)
    {
        return Results.NotFound(new { error = "unknown scan id" });
    }

    if (session.IsRunning)
    {
        return Results.Conflict(new { error = "that scan is still running" });
    }

    var level = tree.GetChildren(session.Result, path ?? string.Empty);
    return level is null
        ? Results.NotFound(new { error = "unknown path or evicted tree" })
        : Results.Json(level);
});

app.MapGet("/api/explorer/list", (string? path, ExplorerService explorer, CancellationToken requestAborted) =>
{
    if (string.IsNullOrWhiteSpace(path))
    {
        return Results.BadRequest(new { error = "path is required" });
    }

    try
    {
        var listing = explorer.List(path, requestAborted);
        return listing is null
            ? Results.NotFound(new { error = "unknown path" })
            : Results.Json(listing);
    }
    catch (OperationCanceledException)
    {
        // Client disconnected mid-enumeration: stop quietly.
        return Results.StatusCode(StatusCodes.Status408RequestTimeout);
    }
});

// Slice 22 results queries: every endpoint below serves bounded DTOs over one finished
// scan's retained tree — never a tree dump. Shared session guards (unknown id → 404,
// still running → 409, evicted tree → 404).
IResult ServeFinishedTree(string id, ScanHost host, Func<ScanSession, IResult> serve)
{
    var session = host.Get(id);
    if (session is null)
    {
        return Results.NotFound(new { error = "unknown scan id" });
    }

    if (session.IsRunning)
    {
        return Results.Conflict(new { error = "that scan is still running" });
    }

    return session.Result is null
        ? Results.NotFound(new { error = "scan result is no longer retained" })
        : serve(session);
}

app.MapGet("/api/scan/{id}/stats", (string id, ScanHost host, ResultsService results) =>
    ServeFinishedTree(id, host, session => Results.Json(results.GetStats(session.Result)!)));

app.MapGet("/api/scan/{id}/largest", (string id, string? kind, int? top, ScanHost host, ResultsService results) =>
{
    kind ??= "file";
    if (kind is not ("file" or "folder"))
    {
        return Results.BadRequest(new { error = "kind must be 'file' or 'folder'" });
    }

    return ServeFinishedTree(id, host, session => Results.Json(results.GetLargest(session.Result, kind, top)));
});

app.MapGet("/api/scan/{id}/filter", (
    string id,
    string? ext,
    long? minSize,
    long? maxSize,
    DateTimeOffset? after,
    DateTimeOffset? before,
    ScanHost host,
    ResultsService results) =>
    ServeFinishedTree(id, host, session =>
        Results.Json(results.GetFiltered(session.Result, ext, minSize, maxSize, after, before))));

app.MapGet("/api/scan/{id}/suggestions", (string id, ScanHost host, ResultsService results) =>
    ServeFinishedTree(id, host, session => Results.Json(results.GetSuggestions(session.Result)!)));

// Slice 23: cleanup queue. Read + add/remove/clear only — nothing here deletes or
// mutates anything on disk; the queue service's sole file write is under
// %LOCALAPPDATA%\Ballast. Delete endpoints arrive with slice 24.
app.MapGet("/api/queue", (QueueService queue) =>
{
    var (count, entries) = queue.List();
    return Results.Json(new Dtos.QueueDto(count, entries));
});

app.MapPost("/api/queue/add", (Dtos.QueueItemDto[]? items, QueueService queue) =>
{
    var outcomes = queue.Add(items);
    return Results.Json(new Dtos.QueueAddResultDto(
        outcomes.Count(o => o.Outcome == "added"),
        outcomes.Select(o => new Dtos.QueueAddOutcomeDto(o.Path, o.Outcome, o.Reason)).ToList()));
});

app.MapPost("/api/queue/remove", (Dtos.QueueRemoveRequest? request, QueueService queue) =>
{
    queue.Remove(request?.Paths);
    return Results.NoContent();
});

app.MapPost("/api/queue/clear", (QueueService queue) =>
{
    queue.Clear();
    return Results.NoContent();
});

async IAsyncEnumerable<SseItem<string>> StreamProgress(ScanHost host, string id, [EnumeratorCancellation] CancellationToken ct)
{
    while (true)
    {
        var snapshot = host.GetSnapshot(id);
        if (snapshot.Status == "running")
        {
            yield return new SseItem<string>(JsonSerializer.Serialize(snapshot, jsonOptions), "progress");
            await Task.Delay(250, ct);
            continue;
        }

        var summary = host.GetSummary(id);
        if (summary is not null)
        {
            yield return new SseItem<string>(JsonSerializer.Serialize(summary, jsonOptions), "done");
        }

        yield break;
    }
}

Console.WriteLine($"Ballast web UI: http://127.0.0.1:{port}");

app.Run();
