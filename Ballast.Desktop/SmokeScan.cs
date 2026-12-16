using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ballast.Desktop;

/// <summary>
/// `--smoke-scan <dir>` (slice 27): headless host check for release/CI. Boots the
/// full in-process host (embedded UI + loopback API), starts a real scan of the given
/// directory through the public API, waits for completion and exits 0 only when
/// everything worked. Replaces the Avalonia smoke path for release (decision 44/57).
/// </summary>
public static class SmokeScan
{
    public static int Run(string path)
    {
        if (!Directory.Exists(path))
        {
            Console.Error.WriteLine($"--smoke-scan: directory not found: {path}");
            return 2;
        }

        using var app = Program.BuildApp(UiAssets.Resolve());
        app.StartAsync().GetAwaiter().GetResult();
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{Program.Port}") };

            // 1. The UI is actually served (embedded bundle, confirm token injected — slice 24).
            using var index = http.GetAsync("/").GetAwaiter().GetResult();
            var html = index.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (!index.IsSuccessStatusCode || !html.Contains("window.__ballastConfirm", StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"--smoke-scan: UI not served correctly (HTTP {(int)index.StatusCode})");
                return 3;
            }

            // 2. Start a real scan through the public API.
            using var start = http.PostAsJsonAsync("/api/scan", new { path }).GetAwaiter().GetResult();
            if (start.StatusCode != HttpStatusCode.Accepted)
            {
                Console.Error.WriteLine($"--smoke-scan: scan start failed (HTTP {(int)start.StatusCode})");
                return 4;
            }

            using var startDoc = JsonDocument.Parse(start.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            var scanId = startDoc.RootElement.GetProperty("scanId").GetString();

            // 3. Wait for completion. While the scan runs, /api/tree/children answers 409;
            //    any other status means the scan reached a terminal state.
            var deadline = DateTime.UtcNow.AddMinutes(5);
            while (true)
            {
                using var probe = http.GetAsync($"/api/tree/children?scanId={scanId}&path=").GetAwaiter().GetResult();
                if (probe.StatusCode != HttpStatusCode.Conflict)
                {
                    break;
                }

                if (DateTime.UtcNow > deadline)
                {
                    Console.Error.WriteLine("--smoke-scan: timed out waiting for the scan to finish");
                    return 5;
                }

                Thread.Sleep(250);
            }

            // 4. Verify the terminal status is completed.
            var sessions = http.GetAsync("/api/sessions").GetAwaiter().GetResult()
                .Content.ReadAsStringAsync().GetAwaiter().GetResult();
            using var sessionsDoc = JsonDocument.Parse(sessions);
            var status = sessionsDoc.RootElement.EnumerateArray()
                .FirstOrDefault(e => e.GetProperty("scanId").GetString() == scanId)
                .GetProperty("status").GetString();

            if (status != "completed")
            {
                Console.Error.WriteLine($"--smoke-scan: scan did not complete (status: {status})");
                return 6;
            }

            Console.WriteLine($"--smoke-scan: ok ({path})");
            return 0;
        }
        finally
        {
            app.StopAsync().GetAwaiter().GetResult();
        }
    }
}
