namespace Ballast.Desktop;

/// <summary>
/// Arg parsing for the desktop host (slice 27): no args → webview window,
/// <c>--web</c> → serve the UI for the browser (decision 51, browser auto-open parked),
/// <c>--smoke-scan <dir></c> → headless scan + exit code (release smoke test).
/// Kept a plain public class so host-bootstrap tests can exercise it directly.
/// </summary>
public sealed class DesktopOptions
{
    public enum RunMode { Window, Web, SmokeScan }

    public RunMode Mode { get; private init; }
    public string? SmokePath { get; private init; }
    public string? Error { get; private init; }

    public static DesktopOptions Parse(string[] args)
    {
        if (args.Length == 0)
        {
            return new DesktopOptions { Mode = RunMode.Window };
        }

        if (args[0] == "--web")
        {
            return new DesktopOptions { Mode = RunMode.Web };
        }

        if (args[0] == "--smoke-scan")
        {
            return args.Length < 2 || string.IsNullOrWhiteSpace(args[1])
                ? new DesktopOptions { Error = "--smoke-scan requires a directory argument" }
                : new DesktopOptions { Mode = RunMode.SmokeScan, SmokePath = args[1] };
        }

        return new DesktopOptions
        {
            Error = $"unknown argument '{args[0]}' — usage: Ballast.Desktop [--web | --smoke-scan <dir>]",
        };
    }
}
