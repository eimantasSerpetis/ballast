using System.Net;
using System.Net.Http.Json;
using System.Text;
using Ballast.Core.Cleanup;
using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 30 regression matrix for the Brief §6 transport guard: every destructive route
/// requires the session confirm header AND confirmed=true; a wrong/missing header or
/// unconfirmed payload is 400 (never touching the executor); no CORS headers anywhere;
/// simple cross-site content types never reach the handler.
/// </summary>
public sealed class ConfirmGuardRegressionTests
{
    private static readonly string[] DestructiveRoutes =
    [
        "/api/queue/delete",
        "/api/queue/delete-all",
        "/api/queue/undo",
    ];

    private static object BodyFor(string route) => route.EndsWith("/undo", StringComparison.Ordinal)
        ? new { confirmed = true }
        : new { paths = Array.Empty<string>(), confirmed = true, permanent = false };

    [Theory]
    [InlineData("/api/queue/delete")]
    [InlineData("/api/queue/delete-all")]
    [InlineData("/api/queue/undo")]
    public async Task DestructiveRoute_MissingHeader_EvenWithConfirmedTrue_Is400(string route)
    {
        using var host = new HostedBallast();
        var response = await host.Client.PostAsJsonAsync(route, BodyFor(route));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Platform.TrashedPaths);
        Assert.Empty(host.Platform.PermanentDeletes);
    }

    [Theory]
    [InlineData("/api/queue/delete")]
    [InlineData("/api/queue/delete-all")]
    [InlineData("/api/queue/undo")]
    public async Task DestructiveRoute_WrongToken_Is400(string route)
    {
        using var host = new HostedBallast();
        using var request = host.ConfirmedPost(route, BodyFor(route), "wrong-token");
        var response = await host.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/queue/delete")]
    [InlineData("/api/queue/delete-all")]
    [InlineData("/api/queue/undo")]
    public async Task DestructiveRoute_HeaderWithoutConfirmedTruePayload_Is400(string route)
    {
        using var host = new HostedBallast();
        var body = route.EndsWith("/undo", StringComparison.Ordinal)
            ? (object)new { confirmed = false }
            : new { paths = Array.Empty<string>(), confirmed = false, permanent = false };
        using var request = host.ConfirmedPost(route, body, host.Token);
        var response = await host.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Platform.TrashedPaths);
        Assert.Empty(host.Platform.PermanentDeletes);
    }

    [Theory]
    [InlineData("/api/queue/delete")]
    [InlineData("/api/queue/delete-all")]
    [InlineData("/api/queue/undo")]
    public async Task DestructiveRoute_ValidHeaderAndPayload_ReachesHandler(string route)
    {
        using var host = new HostedBallast();
        using var request = host.ConfirmedPost(route, BodyFor(route), host.Token);
        var response = await host.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/queue/delete")]
    [InlineData("/api/queue/delete-all")]
    [InlineData("/api/queue/undo")]
    public async Task DestructiveRoute_SimpleTextPlainBody_IsRejected_AndDoesNotAct(string route)
    {
        using var host = new HostedBallast();
        using var content = new StringContent(
            """{"paths":[],"confirmed":true,"permanent":false}""", Encoding.UTF8, "text/plain");
        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = content };
        request.Headers.Add(ConfirmGuard.HeaderName, host.Token);
        var response = await host.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Empty(host.Platform.TrashedPaths);
    }

    [Theory]
    [InlineData("/api/queue/delete")]
    [InlineData("/api/queue/delete-all")]
    [InlineData("/api/queue/undo")]
    public async Task DestructiveRoute_NoCorsHeaders_AndPreflightBlocked(string route)
    {
        using var host = new HostedBallast();

        using var preflight = new HttpRequestMessage(HttpMethod.Options, route);
        preflight.Headers.Add("Origin", "http://evil.example");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", ConfirmGuard.HeaderName);
        var preflightResponse = await host.Client.SendAsync(preflight);
        Assert.False(preflightResponse.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(preflightResponse.Headers.Contains("Access-Control-Allow-Headers"));

        using var request = host.ConfirmedPost(route, BodyFor(route), host.Token);
        request.Headers.Add("Origin", "http://evil.example");
        var response = await host.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Headers"));
    }

    [Fact]
    public async Task DryRun_AndQueueReads_AreReadOnly_AndNeedNoConfirmHeader()
    {
        using var host = new HostedBallast();
        var dryRun = await host.Client.PostAsync("/api/queue/dry-run", null);
        Assert.Equal(HttpStatusCode.OK, dryRun.StatusCode);
        Assert.Empty(host.Platform.TrashedPaths);
        Assert.Empty(host.Platform.PermanentDeletes);

        var queue = await host.Client.GetAsync("/api/queue");
        Assert.Equal(HttpStatusCode.OK, queue.StatusCode);

        var log = await host.Client.GetAsync("/api/queue/log");
        Assert.Equal(HttpStatusCode.OK, log.StatusCode);
        Assert.False(File.Exists(host.ActionLogPath));
    }
}
