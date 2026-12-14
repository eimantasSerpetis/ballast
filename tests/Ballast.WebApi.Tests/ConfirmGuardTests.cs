using System.Net;
using System.Net.Http.Json;
using Ballast.Core.Platform;
using Ballast.WebApi;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 24 guard tests (Brief §6 transport): destructive routes 400 without the session
/// confirm header, 400 with the header but without confirmed=true, and there is no CORS
/// anywhere — a browser page cannot send a custom header cross-origin. The token itself
/// is only embedded in the served HTML. Hosted requests here never pass the guard, so no
/// test touches the real app-data files.
/// </summary>
public sealed class ConfirmGuardTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public ConfirmGuardTests(WebApplicationFactory<Program> factory) => _factory = factory;

    private HttpClient Client() => _factory.CreateClient();

    [Fact]
    public async Task Guard_IsHeaderPlusExplicitConfirm_BothOrNothing()
    {
        var guard = new ConfirmGuard();
        var request = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        Assert.False(guard.IsValid(request.Request, confirmed: true)); // header missing
        request.Request.Headers[ConfirmGuard.HeaderName] = guard.Token;
        Assert.False(guard.IsValid(request.Request, confirmed: false)); // payload not confirmed
        Assert.True(guard.IsValid(request.Request, confirmed: true));
        request.Request.Headers[ConfirmGuard.HeaderName] = "wrong-token";
        Assert.False(guard.IsValid(request.Request, confirmed: true));
    }

    [Theory]
    [InlineData("/api/queue/delete")]
    [InlineData("/api/queue/delete-all")]
    [InlineData("/api/queue/undo")]
    public async Task DestructiveRoutes_WithoutConfirmHeader_Are400(string route)
    {
        var response = await Client().PostAsJsonAsync(route, new { confirmed = true, permanent = false });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DestructiveRoutes_WithHeaderButUnconfirmedPayload_Are400()
    {
        var client = Client();
        var token = _factory.Services.GetRequiredService<ConfirmGuard>().Token;
        Assert.False(string.IsNullOrEmpty(token));

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/queue/delete")
        {
            Content = JsonContent.Create(new { paths = Array.Empty<string>(), confirmed = false, permanent = false }),
        };
        request.Headers.Add(ConfirmGuard.HeaderName, token);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DestructiveRoutes_WithWrongToken_Are400()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/queue/delete-all")
        {
            Content = JsonContent.Create(new { confirmed = true, permanent = false }),
        };
        request.Headers.Add(ConfirmGuard.HeaderName, "not-the-session-token");
        var response = await Client().SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task NoCors_Anywhere_PreflightGetsNoAllowOriginHeader()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/queue/delete");
        request.Headers.Add("Origin", "http://evil.example");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        var response = await Client().SendAsync(request);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Headers"));
    }

    [Fact]
    public async Task ServedHtml_EmbedsTheSessionToken()
    {
        var response = await Client().GetAsync("/");
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // web/dist not built in this environment (dotnet test stays Node-free); the
            // injection logic is still covered by ConfirmGuardTests.Inject_* below.
            return;
        }

        response.EnsureSuccessStatusCode();
        var token = _factory.Services.GetRequiredService<ConfirmGuard>().Token;
        Assert.Contains($"window.{ConfirmGuard.ScriptGlobal}=\"{token}\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void Inject_PlacesTheTokenScript_BeforeHeadClose()
    {
        var withHead = ConfirmGuard.Inject("<html><head></head><body>x</body></html>", "tok123");
        Assert.Equal(
            "<html><head><script>window.__ballastConfirm=\"tok123\";</script></head><body>x</body></html>",
            withHead,
            StringComparer.Ordinal);

        var noHead = ConfirmGuard.Inject("<html><body>x</body></html>", "tok123");
        Assert.StartsWith("<script>window.__ballastConfirm=\"tok123\";</script>", noHead, StringComparison.Ordinal);
    }
}
