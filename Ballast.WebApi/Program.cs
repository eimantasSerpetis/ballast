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

var app = Program.BuildApp();
app.Run();

// Test-hosting anchor: WebApplicationFactory<Program> boots this app (slice-24 guard tests).
public partial class Program
{
    public const int Port = 5155;

    /// <summary>
    /// Builds the loopback app (127.0.0.1 only, decision 51). `uiFiles` serves the React
    /// bundle when the host embeds it (Ballast.Desktop); null falls back to disk discovery.
    /// Slice 27: extracted from top-level statements so the desktop host can run the API
    /// in-process with its own asset provider.
    /// </summary>
    public static WebApplication BuildApp(IFileProvider? uiFiles = null)
    {
    var builder = WebApplication.CreateBuilder();

    // Loopback only (decision 51 browser mode): bind 127.0.0.1 explicitly via Kestrel so no
    // URL configuration can expose the API to the network.
    builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, Port));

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
    builder.Services.AddSingleton(new ShellService(PlatformServices.Instance, RealFileSystem.Instance));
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
    // The token is never logged and never exposed over any JSON route. Only HTML page
    // requests are buffered — API routes (including the SSE progress stream) pass through
    // untouched so streaming is never held back until the scan finishes.
    app.Use(async (context, next) =>
    {
        var path = context.Request.Path;
        var mayBeHtml = !path.StartsWithSegments("/api")
            && (string.IsNullOrEmpty(path.Value)
                || path.Value == "/"
                || path.Value.EndsWith(".html", StringComparison.OrdinalIgnoreCase));
        if (!mayBeHtml)
        {
            await next();
            return;
        }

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
                // Slice 33 (decision 79): a stale cached page would carry a token from a
                // previous host start; never let a client cache the token-bearing HTML.
                context.Response.Headers.CacheControl = "no-store";
                context.Response.Headers.Remove("ETag");
                context.Response.Headers.Remove("Last-Modified");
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
    // UI files: the desktop host passes an embedded provider (Ballast.Desktop); standalone
    // runs discover web/dist on disk. Either way the bundle is optional — the API works
    // without it.
    IFileProvider? provider = uiFiles;
    if (provider is null)
    {
        var distDir = new[]
            {
                Path.Combine(app.Environment.ContentRootPath, "..", "web", "dist"),
                Path.Combine(Environment.CurrentDirectory, "web", "dist"),
            }
            .FirstOrDefault(Directory.Exists);
        if (distDir is not null)
        {
            provider = new PhysicalFileProvider(distDir);
        }
    }

    if (provider is not null)
    {
        // UseDefaultFiles must be told about the provider explicitly — the parameterless
        // overload looks in the environment web root (wwwroot), which doesn't exist here.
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
                HasTree: s.Result is not null,
                Errors: s.Errors))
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

    // Slice 32 (decision 76): non-destructive "Show in File Explorer" — no confirm header,
    // but JSON-only body binding (a cross-site simple content type fails binding → 415).
    app.MapPost("/api/shell/reveal", (Dtos.RevealRequest? body, ShellService shell) =>
    {
        var result = shell.Reveal(body?.Path);
        return result.Status switch
        {
            RevealStatus.Opened => Results.NoContent(),
            RevealStatus.InvalidPath => Results.BadRequest(new { error = result.Error }),
            RevealStatus.NotFound => Results.NotFound(new { error = result.Error }),
            _ => Results.Json(new { error = result.Error }, statusCode: StatusCodes.Status502BadGateway),
        };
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
    IResult ServeFinishedTree(string id, ScanHost host, Func<ScanSession, ScanResult, IResult> serve)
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

        var result = session.Result;
        return result is null
            ? Results.NotFound(new { error = "scan result is no longer retained" })
            : serve(session, result);
    }

    app.MapGet("/api/scan/{id}/stats", (string id, ScanHost host, ResultsService results) =>
        ServeFinishedTree(id, host, (_, result) => Results.Json(results.GetStats(result)!)));

    app.MapGet("/api/scan/{id}/largest", (string id, string? kind, int? top, ScanHost host, ResultsService results) =>
    {
        kind ??= "file";
        if (kind is not ("file" or "folder"))
        {
            return Results.BadRequest(new { error = "kind must be 'file' or 'folder'" });
        }

        return ServeFinishedTree(id, host, (_, result) => Results.Json(results.GetLargest(result, kind, top)));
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
        ServeFinishedTree(id, host, (_, result) =>
            Results.Json(results.GetFiltered(result, ext, minSize, maxSize, after, before))));

    // Slice 31: summaries only (no per-rule item arrays — the old payload could reach tens of MB).
    app.MapGet("/api/scan/{id}/suggestions", (string id, ScanHost host, ResultsService results) =>
        ServeFinishedTree(id, host, (_, result) => Results.Json(results.GetSuggestionSummaries(result)!)));

    app.MapGet("/api/scan/{id}/suggestions/{ruleId}/rows", (
        string id,
        string ruleId,
        string? path,
        int? offset,
        int? limit,
        string? view,
        long? minBytes,
        string? scope,
        ScanHost host,
        ResultsService results) =>
    {
        var viewNorm = string.IsNullOrWhiteSpace(view) ? "folders" : view.Trim().ToLowerInvariant();
        if (viewNorm is not ("folders" or "files"))
        {
            return Results.BadRequest(new { error = "view must be 'folders' or 'files'" });
        }

        if (!TryParseScope(scope, out var scopeNorm))
        {
            return Results.BadRequest(new { error = "scope must be 'matchedFiles' or 'folderTotal'" });
        }

        return ServeFinishedTree(id, host, (_, result) =>
        {
            var page = results.GetSuggestionRows(
                result, ruleId, path, offset, limit, viewNorm, minBytes, scopeNorm);
            return page is null
                ? Results.NotFound(new { error = "unknown rule or path" })
                : Results.Json(page);
        });
    });

    // Decision 74: group selection queues matched files, never the folder itself (folder-subtree
    // rules keep queueing the folder). Non-destructive queue add — no confirm header.
    app.MapPost("/api/queue/add-suggestion", (
        Dtos.QueueAddSuggestionRequest? request,
        ScanHost host,
        ResultsService results,
        QueueService queue) =>
    {
        if (request is null || string.IsNullOrWhiteSpace(request.ScanId) || string.IsNullOrWhiteSpace(request.RuleId))
        {
            return Results.BadRequest(new { error = "scanId and ruleId are required" });
        }

        if (!TryParseScope(request.Scope, out var scopeNorm))
        {
            return Results.BadRequest(new { error = "scope must be 'matchedFiles' or 'folderTotal'" });
        }

        var session = host.Get(request.ScanId);
        if (session is null)
        {
            return Results.NotFound(new { error = "unknown scan id" });
        }

        if (session.IsRunning)
        {
            return Results.Conflict(new { error = "that scan is still running" });
        }

        var scanResult = session.Result;
        if (scanResult is null)
        {
            return Results.NotFound(new { error = "scan result is no longer retained" });
        }

        var items = results.ResolveSuggestionAdd(
            scanResult, session.Id, request.RuleId, request.FolderPath, request.MinBytes, scopeNorm);
        if (items is null)
        {
            return Results.NotFound(new { error = "unknown rule or folder" });
        }

        var outcomes = queue.Add(items);
        return Results.Json(new Dtos.QueueAddResultDto(
            outcomes.Count(o => o.Outcome == "added"),
            outcomes.Select(o => new Dtos.QueueAddOutcomeDto(o.Path, o.Outcome, o.Reason)).ToList()));
    });

    static bool TryParseScope(string? raw, out SuggestionScope scope)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case null or "" or "matchedfiles":
                scope = SuggestionScope.MatchedFiles;
                return true;
            case "foldertotal":
                scope = SuggestionScope.FolderTotal;
                return true;
            default:
                scope = SuggestionScope.MatchedFiles;
                return false;
        }
    }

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

    Console.WriteLine($"Ballast web UI: http://127.0.0.1:{Port}");
        return app;
    }
}

