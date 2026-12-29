using Ballast.Desktop;
using Microsoft.Extensions.FileProviders;

namespace Ballast.Desktop.Tests;

/// <summary>Host bootstrap unit tests (slice 27): arg parsing and embedded-asset resolution.</summary>
public class HostBootstrapTests
{
    // --- DesktopOptions.Parse ---

    [Fact]
    public void Parse_NoArgs_DefaultsToWindow()
    {
        var options = DesktopOptions.Parse([]);
        Assert.Equal(DesktopOptions.RunMode.Window, options.Mode);
        Assert.Null(options.Error);
    }

    [Fact]
    public void Parse_Web_SetsWebMode()
    {
        var options = DesktopOptions.Parse(["--web"]);
        Assert.Equal(DesktopOptions.RunMode.Web, options.Mode);
        Assert.Null(options.Error);
    }

    [Fact]
    public void Parse_SmokeScan_WithDirectory_SetsModeAndPath()
    {
        var options = DesktopOptions.Parse(["--smoke-scan", @"C:\fixture"]);
        Assert.Equal(DesktopOptions.RunMode.SmokeScan, options.Mode);
        Assert.Equal(@"C:\fixture", options.SmokePath);
    }

    [Fact]
    public void Parse_SmokeScanWithoutPath_ReportsError()
    {
        var options = DesktopOptions.Parse(["--smoke-scan"]);
        Assert.NotNull(options.Error);
    }

    [Theory]
    [InlineData("--verbose")]
    [InlineData("-w")]
    public void Parse_UnknownArg_ReportsError(string arg)
    {
        var options = DesktopOptions.Parse([arg]);
        Assert.NotNull(options.Error);
        Assert.Contains(arg, options.Error, StringComparison.Ordinal);
    }

    // --- UiAssets.Resolve ---

    /// <summary>The bundle is embedded only when web/dist existed at build time (Node-free
    /// builds skip it) — Resolve() must agree with what the assembly actually carries.</summary>
    [Fact]
    public void Resolve_MatchesEmbeddedResources()
    {
        var resources = typeof(UiAssets).Assembly.GetManifestResourceNames();
        var provider = UiAssets.Resolve();

        if (resources.Length == 0)
        {
            Assert.Null(provider);
            return;
        }

        Assert.IsType<EmbeddedFileProvider>(provider);
        // index.html lives at the LinkBase root — resolvable from the embedded provider.
        var index = provider!.GetFileInfo("index.html");
        Assert.True(index.Exists);
        Assert.True(index.Length > 0);
    }

    [Fact]
    public void Resolve_WhenEmbedded_IncludesViteAssets()
    {
        var resources = typeof(UiAssets).Assembly.GetManifestResourceNames();
        if (resources.Length == 0)
        {
            return; // bundle absent at build time; nothing to assert
        }

        Assert.Contains(resources, r => r.StartsWith("Ballast.Desktop.wwwroot.assets.", StringComparison.Ordinal));
    }

    // --- WindowIcon (slice 28) ---

    [Fact]
    public void EnsureFile_ExtractsEmbeddedIcon()
    {
        var path = WindowIcon.EnsureFile();

        Assert.NotNull(path);
        Assert.True(File.Exists(path));
        Assert.True(new FileInfo(path).Length > 0);
        Assert.Equal(path, WindowIcon.EnsureFile());
    }
}
