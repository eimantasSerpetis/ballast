using System.Net;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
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
    });

builder.Services.AddSingleton(scanHost);
builder.Services.AddSingleton(new TargetsService(PlatformServices.Instance, store));
builder.Services.AddSingleton(new TreeService(() => scanHost.LastResult));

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

app.MapPost("/api/scan", (Dtos.StartScanRequest request, ScanHost host) =>
{
    if (string.IsNullOrWhiteSpace(request.Path))
    {
        return Results.BadRequest(new { error = "path is required" });
    }

    return host.TryStart(request.Path)
        ? Results.Accepted()
        : Results.Conflict(new { error = "a scan is already running" });
});

app.MapGet("/api/scan/progress", (ScanHost host, CancellationToken requestAborted) =>
    TypedResults.ServerSentEvents(StreamProgress(host, requestAborted)));

app.MapPost("/api/scan/cancel", (ScanHost host) =>
{
    host.Cancel();
    return Results.NoContent();
});

app.MapGet("/api/tree/children", (string? path, TreeService tree, ScanHost host) =>
{
    if (host.Status == ScanStatus.Running)
    {
        return Results.Conflict(new { error = "a scan is running" });
    }

    var level = tree.GetChildren(path ?? string.Empty);
    return level is null
        ? Results.NotFound(new { error = "no scan result or unknown path" })
        : Results.Json(level);
});

async IAsyncEnumerable<SseItem<string>> StreamProgress(ScanHost host, [EnumeratorCancellation] CancellationToken ct)
{
    while (true)
    {
        var snapshot = host.GetSnapshot();
        var running = snapshot.Status is "running" or "idle";
        if (snapshot.Status != "idle")
        {
            yield return new SseItem<string>(JsonSerializer.Serialize(snapshot, jsonOptions), "progress");
        }

        if (!running)
        {
            var summary = host.GetSummary();
            if (summary is not null)
            {
                yield return new SseItem<string>(JsonSerializer.Serialize(summary, jsonOptions), "done");
            }

            yield break;
        }

        await Task.Delay(250, ct);
    }
}

Console.WriteLine($"Ballast web UI: http://127.0.0.1:{port}");

app.Run();
