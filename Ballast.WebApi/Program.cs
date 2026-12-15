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

// Slice 26 (decision 63): full trees of the last scans, gzip JSON under %LOCALAPPDATA%\Ballast\scans.
// Persisted after each finished scan so history rows reopen without a rescan; retention (last 5,
// 64 MB per-tree cap) is enforced by ScanTreeStore.Retain over the newest-first history.
var scanTrees = new ScanTreeStore(BallastPaths.ScansDir);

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
        // Scan history (decision 58): metadata + persisted tree (decision 63), appended at
        // completion and cancel. Tree first: the row must not point at a file that is not
        // written yet. Nothing here is fatal — a failed save just means rescan-on-reopen.
        if (session.Status is ScanStatus.Completed or ScanStatus.Cancelled)
        {
            var treeFile = session.Result is null ? null : scanTrees.Save(session.Id, session.Result);
            history.Append(new HistoryEntry(
                session.Target,
                session.StartedUtc,
                (long)session.Duration.TotalMilliseconds,
                session.Status.ToString().ToLowerInvariant(),
                session.Files,
                session.Folders,
                session.Bytes,
                session.Id,
                treeFile));
            scanTrees.Retain(history.Load());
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
var queueService = new QueueService(
    BallastPaths.QueuePath, RealFileSystem.Instance, PlatformServices.Instance.GetProtectedPaths());
builder.Services.AddSingleton(queueService);

// Slice 24: session confirm guard + safe-delete orchestration (all deletion logic in Core's
// CleanupExecutor). Loopback-only binding + no CORS + header token + confirmed payload.
var confirmGuard = new ConfirmGuard();
builder.Services.AddSingleton(confirmGuard);
builder.Services.AddSingleton(new QueueCleanupService(
    queueService,
    PlatformServices.Instance, // IPlatformServices + IProtectedPathSource in one
    PlatformServices.Instance,
    BallastPaths.ActionLogPath));

var app = builder.Build();

// Inject the session confirm token into every served HTML page (Brief §6 transport):
// the browser app reads window.__ballastConfirm and echoes it in X-Ballast-Confirm.
// The token is never logged and never exposed over any JSON route.
app.Use(async (context, next) =>
{
    var original = context.Response.Body;
    await using var buffer = new MemoryStream();
    context.Response.Body = buffer;
    try
    {
        await next();
        if (buffer.Length > 0
            && context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
        {
            buffer.Position = 0;
            using var reader = new StreamReader(buffer, leaveOpen: true);
            var injected = ConfirmGuard.Inject(await reader.ReadToEndAsync(), confirmGuard.Token);
            context.Response.Headers.ContentLength = null;
            var bytes = System.Text.Encoding.UTF8.GetBytes(injected);
            await original.WriteAsync(bytes);
        }
        else
        {
            buffer.Position = 0;
            await buffer.CopyToAsync(original);
        }
    }
    finally
    {
        context.Response.Body = original;
    }
});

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
{
    // Slice 26: past scans with a persisted tree reappear as (metadata) sessions after a host
    // restart; their trees load lazily on first tree request.
    host.HydratePersisted(history.Load(), scanTrees);
    return Results.Json(host.Store.ListFinished()
        .Select(s => new Dtos.SessionDto(
            s.Id,
            s.Target,
            s.Status.ToString().ToLowerInvariant(),
            s.Files,
            s.Folders,
            s.Bytes,
            s.Duration.TotalSeconds,
            HasTree: s.HasTree))
        .ToList());
});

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
// %LOCALAPPDATA%\Ballast.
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

// Slice 24: the destructive chain. Dry-run is read-only (same quota-aware review the
// executor's callers get); delete/delete-all/undo sit behind the session confirm guard —
// header token AND confirmed=true payload, anything else → 400.
IResult Guarded(HttpRequest request, bool confirmed, Func<IResult> serve) =>
    confirmGuard.IsValid(request, confirmed)
        ? serve()
        : Results.BadRequest(new { error = "confirmation required: X-Ballast-Confirm header and confirmed=true payload" });

app.MapPost("/api/queue/dry-run", (QueueCleanupService cleanup) => Results.Json(cleanup.DryRun()));

app.MapPost("/api/queue/delete", (HttpRequest request, Dtos.QueueDeleteRequest? body, QueueCleanupService cleanup) =>
    body is null
        ? Results.BadRequest(new { error = "request body required" })
        : Guarded(request, body.Confirmed, () => Results.Json(cleanup.Delete(body.Paths, body.Permanent, body.Confirmed))));

app.MapPost("/api/queue/delete-all", (HttpRequest request, Dtos.QueueDeleteRequest? body, QueueCleanupService cleanup) =>
    body is null
        ? Results.BadRequest(new { error = "request body required" })
        : Guarded(request, body.Confirmed, () => Results.Json(cleanup.Delete(null, body.Permanent, body.Confirmed))));

app.MapPost("/api/queue/undo", (HttpRequest request, Dtos.QueueUndoRequest? body, QueueCleanupService cleanup) =>
    Guarded(request, body?.Confirmed ?? false, () => Results.Json(cleanup.Undo())));

app.MapGet("/api/queue/log", (int? tail, QueueCleanupService cleanup) =>
    Results.Json(cleanup.LogTail(tail ?? 200)));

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

// Test-hosting anchor: lets WebApplicationFactory<Program> boot this top-level app
// (guard endpoint tests, slice 24).
public partial class Program { }
