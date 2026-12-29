using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Ballast.WebApi;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 32 (decision 76): POST /api/shell/reveal — non-destructive, no confirm header,
/// JSON-only body binding (cross-site simple content types fail → 415), no CORS,
/// 204/404/400/502 result mapping, and the fake platform records the reveal call.
/// </summary>
public sealed class ShellApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly FakePlatformServices _platform = new();
    private readonly FakeFs _fs = new();

    public ShellApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        _fs.AddDirectory(@"C:\data");
        _fs.AddDirectory(@"C:\data\folder");
        _fs.AddFile(@"C:\data\file.txt", 10);
    }

    private HttpClient Client() =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ShellService>();
                services.AddSingleton(new ShellService(_platform, _fs));
            });
        }).CreateClient();

    [Fact]
    public async Task Reveal_Folder_Returns204_AndCallsPlatform()
    {
        var response = await Client().PostAsJsonAsync("/api/shell/reveal", new { path = @"C:\data\folder" });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([@"C:\data\folder"], _platform.RevealRequests);
    }

    [Fact]
    public async Task Reveal_File_Returns204_AndCallsPlatform()
    {
        var response = await Client().PostAsJsonAsync("/api/shell/reveal", new { path = @"C:\data\file.txt" });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([@"C:\data\file.txt"], _platform.RevealRequests);
    }

    [Fact]
    public async Task Reveal_MissingPath_Returns404_AndDoesNotCallPlatform()
    {
        var response = await Client().PostAsJsonAsync("/api/shell/reveal", new { path = @"C:\data\nope.txt" });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_platform.RevealRequests);
        Assert.Contains("does not exist", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("relative\\path")]
    [InlineData(".")]
    [InlineData("")]
    public async Task Reveal_RelativeOrMalformedPath_Returns400(string path)
    {
        var response = await Client().PostAsJsonAsync("/api/shell/reveal", new { path });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_platform.RevealRequests);
    }

    [Fact]
    public async Task Reveal_OsFailure_Returns502Json_NotUnhandled()
    {
        _platform.RevealSucceeds = false;
        var response = await Client().PostAsJsonAsync("/api/shell/reveal", new { path = @"C:\data\folder" });
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.TryGetProperty("error", out _));
    }

    [Fact]
    public async Task Reveal_TextPlainBody_IsRejected()
    {
        using var content = new StringContent("""{"path":"C:\\data\\folder"}""", Encoding.UTF8, "text/plain");
        var response = await Client().PostAsync("/api/shell/reveal", content);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Empty(_platform.RevealRequests);
    }

    [Fact]
    public async Task Reveal_FormBody_IsRejected()
    {
        using var content = new FormUrlEncodedContent([new KeyValuePair<string, string>("path", @"C:\data\folder")]);
        var response = await Client().PostAsync("/api/shell/reveal", content);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Empty(_platform.RevealRequests);
    }

    [Fact]
    public async Task Reveal_NeedsNoConfirmHeader_AndHasNoCorsHeaders()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/shell/reveal")
        {
            Content = JsonContent.Create(new { path = @"C:\data\folder" }),
        };
        request.Headers.Add("Origin", "http://evil.example");
        var response = await Client().SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Headers"));
    }

    [Fact]
    public async Task Preflight_ToReveal_GetsNoAllowOrigin()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/shell/reveal");
        request.Headers.Add("Origin", "http://evil.example");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        var response = await Client().SendAsync(request);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Headers"));
    }
}
