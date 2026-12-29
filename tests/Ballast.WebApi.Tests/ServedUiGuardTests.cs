using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 33 (decision 79): the gap that let J7 through — the served page's injected
/// token must actually authorize a guarded route, the HTML must never be cached, and a
/// token from a previous host start must be refused (the page re-fetches it once).
/// </summary>
public sealed class ServedUiGuardTests
{
    private static readonly Regex TokenPattern = new(@"window\.__ballastConfirm=""([^""]+)""", RegexOptions.Compiled);

    private static string? ExtractToken(string html) => TokenPattern.Match(html) is { Success: true } m ? m.Groups[1].Value : null;

    private static string? FindWebApiProjectDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Ballast.WebApi");
            if (File.Exists(Path.Combine(candidate, "Ballast.WebApi.csproj"))
                && File.Exists(Path.Combine(dir.FullName, "web", "dist", "index.html")))
            {
                return candidate;
            }
        }

        return null;
    }

    [Fact]
    public async Task ServedHtml_IsNoStore_ItsTokenDeletes_AndAnOldBootTokenIs400()
    {
        var webApiDir = FindWebApiProjectDir();
        if (webApiDir is null)
        {
            // web/dist not built (dotnet test stays Node-free); the CI/owner build serves it.
            return;
        }

        // The app discovers web/dist from the working directory (Path.Combine(CWD, "web", "dist"));
        // testhost runs from its bin folder, so point it at the repo root for this test.
        var repoRoot = Path.GetFullPath(Path.Combine(webApiDir, ".."));
        var previousCwd = Environment.CurrentDirectory;
        Environment.CurrentDirectory = repoRoot;
        try
        {
            using var first = new HostedBallast();
            var page = await first.Client.GetAsync("/");
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.True(page.Headers.CacheControl?.NoStore);
            Assert.Null(page.Headers.ETag);
            Assert.Null(page.Content.Headers.LastModified);

            var token = ExtractToken(await page.Content.ReadAsStringAsync());
            Assert.False(string.IsNullOrEmpty(token));
            Assert.Equal(first.Token, token);

            // The served token authorizes a guarded route on the fake platform.
            const string file = @"C:\data\fixture.bin";
            first.Fs.AddFile(file, 123);
            var add = await first.Client.PostAsJsonAsync(
                "/api/queue/add",
                new[] { new { path = file, isDirectory = false, bytes = 123L, risk = "review", sourceScanId = "" } });
            add.EnsureSuccessStatusCode();
            using var delete = first.ConfirmedPost(
                "/api/queue/delete",
                new { paths = new[] { file }, confirmed = true, permanent = false },
                token);
            var deleted = await first.Client.SendAsync(delete);
            Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
            Assert.Equal([file], first.Platform.TrashedPaths);

            // A non-HTML route never carries no-store (API responses unchanged).
            var api = await first.Client.GetAsync("/api/targets");
            api.EnsureSuccessStatusCode();
            Assert.False(api.Headers.CacheControl?.NoStore ?? false);

            // Second host boot: a fresh per-startup token; the old page's token gets 400.
            using var second = new HostedBallast();
            Assert.NotEqual(token, second.Token);
            using var stale = second.ConfirmedPost(
                "/api/queue/delete",
                new { paths = Array.Empty<string>(), confirmed = true, permanent = false },
                token);
            var refused = await second.Client.SendAsync(stale);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Empty(second.Platform.TrashedPaths);
        }
        finally
        {
            Environment.CurrentDirectory = previousCwd;
        }
    }
}
