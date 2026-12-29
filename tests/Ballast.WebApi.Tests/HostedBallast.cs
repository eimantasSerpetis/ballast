using System.Net.Http.Json;
using Ballast.Core.Cleanup;
using Ballast.Core.Rules;
using Ballast.Core.Scanning;
using Ballast.Core.Settings;
using Ballast.WebApi;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Hosted API test rig (slice 30): boots the real app over a fake filesystem + fake
/// platform and temp app-data files. All service singletons that touch the OS or
/// %LOCALAPPDATA% are replaced so tests never touch real user data.
/// </summary>
internal sealed class HostedBallast : IDisposable
{
    public string TempDirectory { get; }
    public string ActionLogPath { get; }
    public string QueuePath { get; }
    public FakeFs Fs { get; } = new();
    public FakePlatformServices Platform { get; }
    public ScanHost ScanHost { get; }
    public ResultsService Results { get; }
    public QueueService Queue { get; }
    public QueueCleanupService Cleanup { get; }
    public ConfirmGuard Guard { get; }
    public WebApplicationFactory<Program> Factory { get; }
    public HttpClient Client { get; }
    public string Token => Guard.Token;

    public HostedBallast(
        ScanRunner? runner = null,
        IReadOnlyList<CleanupRule>? rules = null,
        IReadOnlyList<string>? protectedPaths = null,
        Func<DateTimeOffset>? now = null)
    {
        TempDirectory = Path.Combine(Path.GetTempPath(), $"ballast-hosted-{Guid.NewGuid():N}");
        Directory.CreateDirectory(TempDirectory);
        ActionLogPath = Path.Combine(TempDirectory, "actions.jsonl");
        QueuePath = Path.Combine(TempDirectory, "queue.json");

        Platform = new FakePlatformServices { Protected = protectedPaths ?? [] };
        ScanHost = new ScanHost(
            runner ?? ((path, progress, cancellationToken) =>
                Scanner.Scan(Fs, path, ScannerOptions.Default, progress, cancellationToken)));
        Results = new ResultsService(rules ?? [], Platform.Protected);
        Queue = new QueueService(QueuePath, Fs, Platform.Protected);
        Cleanup = new QueueCleanupService(Queue, Platform, Platform, ActionLogPath, now);
        var treeService = new TreeService(Platform.Protected);
        var explorerService = new ExplorerService(Fs);
        var shellService = new ShellService(Platform, Fs);
        var settings = new SettingsStore(Path.Combine(TempDirectory, "settings.json"));
        var history = new HistoryStore(Path.Combine(TempDirectory, "history.json"));
        var targets = new TargetsService(Platform, settings, history);

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ScanHost>();
                services.AddSingleton(ScanHost);
                services.RemoveAll<TreeService>();
                services.AddSingleton(treeService);
                services.RemoveAll<ExplorerService>();
                services.AddSingleton(explorerService);
                services.RemoveAll<ShellService>();
                services.AddSingleton(shellService);
                services.RemoveAll<ResultsService>();
                services.AddSingleton(Results);
                services.RemoveAll<QueueService>();
                services.AddSingleton(Queue);
                services.RemoveAll<QueueCleanupService>();
                services.AddSingleton(Cleanup);
                services.RemoveAll<TargetsService>();
                services.AddSingleton(targets);
            });
        });

        Client = Factory.CreateClient();
        Guard = Factory.Services.GetRequiredService<ConfirmGuard>();
    }

    public HttpRequestMessage ConfirmedPost(string route, object? body = null, string? token = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, route);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (token is not null)
        {
            request.Headers.Add(ConfirmGuard.HeaderName, token);
        }

        return request;
    }

    /// <summary>Reads the SSE progress stream to completion and returns its raw event text.</summary>
    public async Task<string> WaitForProgressDone(string scanId)
    {
        using var response = await Client.GetAsync($"/api/scan/{scanId}/progress");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>Polls until a scan reaches a terminal state (or fails the test on timeout).</summary>
    public async Task WaitForTerminal(string scanId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var sessions = await Client.GetFromJsonAsync<Dtos.SessionDto[]>("/api/sessions");
            var match = sessions?.FirstOrDefault(s => s.ScanId == scanId);
            if (match is not null && match.Status != "running")
            {
                return;
            }

            await Task.Delay(15);
        }

        throw new TimeoutException($"scan {scanId} did not finish");
    }

    public async Task<string> StartAndWait(string path)
    {
        var started = await Client.PostAsJsonAsync("/api/scan", new { path });
        started.EnsureSuccessStatusCode();
        var dto = await started.Content.ReadFromJsonAsync<Dtos.StartScanResponseDto>();
        var id = dto!.ScanId;
        await WaitForTerminal(id);
        return id;
    }

    public void Dispose()
    {
        Client.Dispose();
        Factory.Dispose();
        try
        {
            Directory.Delete(TempDirectory, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }
}
