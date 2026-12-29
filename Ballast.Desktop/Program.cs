using Photino.NET;

namespace Ballast.Desktop;

/// <summary>
/// Desktop entry (slice 27). One host, two faces (decision 51): the webview window and
/// the `--web` browser mode both talk to the same loopback API served in-process by
/// Ballast.WebApi. Nothing here ever binds beyond 127.0.0.1.
/// </summary>
internal static class Entry
{
    // STA is mandatory: WebView2's environment creation fails silently (black window) on
    // an MTA thread, which is the console-app default. The Photino window + message loop
    // also belong on this thread; the API server runs in the background instead.
    [STAThread]
    public static int Main(string[] args)
    {
        var options = DesktopOptions.Parse(args);
        if (options.Error is not null)
        {
            Console.Error.WriteLine(options.Error);
            return 2;
        }

        try
        {
            return options.Mode switch
            {
                DesktopOptions.RunMode.Web => RunWeb(),
                DesktopOptions.RunMode.SmokeScan => SmokeScan.Run(options.SmokePath!),
                _ => RunWindow(),
            };
        }
        catch (Exception ex)
        {
            // Most common failure: another Ballast instance already owns port 5155.
            Console.Error.WriteLine($"Ballast failed to start: {ex.Message}");
            return 3;
        }
    }

    /// <summary>Webview window (Photino → OS WebView2) loading the served app by URL.</summary>
    private static int RunWindow()
    {
        var ui = UiAssets.Resolve();
        if (ui is null)
        {
            Console.WriteLine(UiAssets.MissingMessage);
        }

        using var app = Program.BuildApp(ui);
        app.StartAsync().GetAwaiter().GetResult();
        try
        {
            var win = new PhotinoWindow()
                .SetTitle("Ballast")
                .SetSize(1200, 800)
                // Matches the web shell minimum (decision 49; slice 29).
                .SetMinSize(560, 400)
                .SetUseOsDefaultLocation(false);
            // Photino.NET 4.0.16 exposes SetIconFile(path); .ico window icons are Windows-only.
            if (OperatingSystem.IsWindows())
            {
                var iconPath = WindowIcon.EnsureFile();
                if (iconPath is not null)
                {
                    win.SetIconFile(iconPath);
                }
            }
            win.Center();
            win.Load(new Uri($"http://127.0.0.1:{Program.Port}/"));
            win.WaitForClose(); // blocks the main thread until the user closes the window
        }
        finally
        {
            app.StopAsync().GetAwaiter().GetResult();
        }

        return 0;
    }

    /// <summary>`--web`: no webview — serve the same app for the browser and block. The
    /// URL is printed (browser auto-open is parked in docs/backlog.md).</summary>
    private static int RunWeb()
    {
        var ui = UiAssets.Resolve();
        if (ui is null)
        {
            Console.WriteLine(UiAssets.MissingMessage);
        }

        using var app = Program.BuildApp(ui);
        Console.WriteLine($"Ballast is running at http://127.0.0.1:{Program.Port} — press Ctrl+C to stop.");
        app.Run();
        return 0;
    }
}
