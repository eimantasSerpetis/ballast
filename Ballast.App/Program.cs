using Avalonia;
using System;

namespace Ballast.App;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        // Headless smoke path for the release workflow (slice 10): exercises the
        // published (possibly trimmed) single-file bundle by scanning a tiny
        // fixture directory and exiting. Not a user feature; never writes anything.
        if (args.Length == 2 && args[0] == "--smoke-scan")
        {
            return RunSmokeScan(args[1]);
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    private static int RunSmokeScan(string path)
    {
        try
        {
            var fileSystem = Ballast.Platform.RealFileSystem.Instance;
            if (!fileSystem.DirectoryExists(path))
            {
                return 2;
            }

            var result = Ballast.Core.Scanning.Scanner.Scan(fileSystem, path);
            return result.Root.TotalSize >= 0 ? 0 : 3;
        }
        catch (Exception)
        {
            return 1;
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
