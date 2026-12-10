using System.Diagnostics;
using System.Globalization;
using Ballast.Core.FileSystem;
using Ballast.Core.Scanning;
using Ballast.Platform;

namespace Ballast.Cli;

internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
        }
        catch
        {
            // Non-seekable/odd consoles may reject encoding changes; keep defaults.
        }

        if (args.Length == 0)
        {
            Console.WriteLine("Ballast v0.1.0-dev");
            Console.WriteLine("Usage: ballast scan <path> [--workers N] [--depth N] [--all]");
            return 0;
        }

        return args[0] switch
        {
            "scan" => RunScan(args[1..]),
            _ => UnknownCommand(args[0]),
        };
    }

    private static int UnknownCommand(string command)
    {
        Console.WriteLine($"Unknown command '{command}'.");
        Console.WriteLine("Usage: ballast scan <path> [--workers N] [--depth N] [--all]");
        return 2;
    }

    private static int RunScan(string[] args)
    {
        string? path = null;
        var workers = 0;
        var depth = 3;
        var showAll = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--workers":
                    if (!TryNextInt(args, ref i, out workers))
                    {
                        return BadUsage("--workers requires a number.");
                    }
                    break;
                case "--depth":
                    if (!TryNextInt(args, ref i, out depth))
                    {
                        return BadUsage("--depth requires a number.");
                    }
                    break;
                case "--all":
                    showAll = true;
                    break;
                default:
                    if (args[i].StartsWith('-'))
                    {
                        return BadUsage($"Unknown option '{args[i]}'.");
                    }
                    if (path is not null)
                    {
                        return BadUsage("Multiple paths given.");
                    }
                    path = args[i];
                    break;
            }
        }

        if (path is null)
        {
            return BadUsage("Missing <path>.");
        }

        var fileSystem = RealFileSystem.Instance;
        if (!fileSystem.DirectoryExists(path))
        {
            Console.WriteLine($"Not a directory: {path}");
            return 1;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true; // keep the process alive so partial results can be printed
            cts.Cancel();
        };

        Console.WriteLine($"Scanning {path} with {(workers > 0 ? workers : Environment.ProcessorCount)} workers...");
        var stopwatch = Stopwatch.StartNew();
        var result = Scanner.Scan(fileSystem, path, new ScannerOptions { WorkerCount = workers }, cts.Token);
        stopwatch.Stop();

        Console.WriteLine();
        PrintNode(result.Root, indent: 0, remainingDepth: showAll ? int.MaxValue : depth);

        var stats = result.Statistics;
        Console.WriteLine();
        Console.WriteLine(
            $"Scanned in {stopwatch.Elapsed.TotalSeconds.ToString("0.0#", CultureInfo.InvariantCulture)} s: " +
            $"{stats.Files} files, {stats.Directories} directories, " +
            $"{stats.ReparsePoints} reparse points (not followed), {stats.Errors} errors");
        Console.WriteLine($"Total size: {FormatSize(result.Root.TotalSize)}");

        if (result.Cancelled)
        {
            Console.WriteLine("Scan was cancelled - totals cover completed parts only.");
        }

        if (result.Errors.Count > 0)
        {
            Console.WriteLine();
            foreach (var error in result.Errors.Take(20))
            {
                Console.WriteLine($"  [{error.Kind}] {error.Path}" + (error.Message is null ? "" : $": {error.Message}"));
            }
            if (result.Errors.Count > 20)
            {
                Console.WriteLine($"  ... and {result.Errors.Count - 20} more");
            }
        }

        return 0;
    }

    private static int BadUsage(string message)
    {
        Console.WriteLine(message);
        Console.WriteLine("Usage: ballast scan <path> [--workers N] [--depth N] [--all]");
        return 2;
    }

    private static bool TryNextInt(string[] args, ref int i, out int value)
    {
        value = 0;
        if (i + 1 >= args.Length || !int.TryParse(args[i + 1], out value) || value < 0)
        {
            return false;
        }
        i++;
        return true;
    }

    private static void PrintNode(SizeNode node, int indent, int remainingDepth)
    {
        var flags = new List<string>();
        if (node.IsReparsePoint)
        {
            flags.Add("reparse point, not followed");
        }
        if (!node.IsComplete)
        {
            flags.Add("incomplete");
        }
        if (node.HasErrors)
        {
            flags.Add("enumeration errors");
        }
        var flagText = flags.Count > 0 ? $"  [{string.Join(", ", flags)}]" : "";

        var parent = node.Parent;
        var percent = parent is not null && parent.TotalSize > 0
            ? $"  {PercentOf(node.TotalSize, parent.TotalSize)}"
            : "";

        Console.WriteLine(
            new string(' ', indent * 2) +
            (node.Name.Length == 0 ? "(root)" : node.Name) +
            $"  {FormatSize(node.TotalSize)}" +
            percent +
            flagText);

        if (remainingDepth <= 0)
        {
            return;
        }

        foreach (var child in node.Children
                     .OrderByDescending(c => c.TotalSize)
                     .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            PrintNode(child, indent + 1, remainingDepth - 1);
        }
    }

    private static string PercentOf(long part, long whole)
    {
        var percent = (int)Math.Round(part * 100.0 / whole);
        return $"{percent.ToString(CultureInfo.InvariantCulture)}%";
    }

    private static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{value.ToString("0", CultureInfo.InvariantCulture)} {units[unit]}"
            : $"{value.ToString("0.0", CultureInfo.InvariantCulture)} {units[unit]}";
    }
}
