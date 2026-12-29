using System.Diagnostics;
using System.Globalization;
using Ballast.Core.Cleanup;
using Ballast.Core.Filters;
using Ballast.Core.FileSystem;
using Ballast.Core.Formatting;
using Ballast.Core.Reporting;
using Ballast.Core.Rules;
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
            Console.WriteLine("Usage: ballast scan <path> [--workers N] [--depth N] [--all] [--out report.json]");
            Console.WriteLine("       ballast bench <path> [--workers N]");
            Console.WriteLine("       ballast report <report.json> [--top N] [--filter size>=100MB --filter ext=mp4 --filter age>=30d]");
            Console.WriteLine("       ballast suggest <path> [--workers N]");
            Console.WriteLine("       ballast clean <report.json> --dry-run");
            Console.WriteLine("       ballast reveal <path>");
            return 0;
        }

        return args[0] switch
        {
            "scan" => RunScan(args[1..]),
            "bench" => RunBench(args[1..]),
            "report" => RunReport(args[1..]),
            "suggest" => RunSuggest(args[1..]),
            "clean" => RunClean(args[1..]),
            "reveal" => RunReveal(args[1..]),
            _ => UnknownCommand(args[0]),
        };
    }

    private static int UnknownCommand(string command)
    {
        Console.WriteLine($"Unknown command '{command}'.");
        Console.WriteLine("Usage: ballast scan <path> [--workers N] [--depth N] [--all] [--out report.json]");
        Console.WriteLine("       ballast bench <path> [--workers N]");
        Console.WriteLine("       ballast report <report.json> [--top N] [--filter size>=100MB --filter ext=mp4 --filter age>=30d]");
        Console.WriteLine("       ballast suggest <path> [--workers N]");
        Console.WriteLine("       ballast clean <report.json> --dry-run");
        Console.WriteLine("       ballast reveal <path>");
        return 2;
    }

    /// <summary>Slice 32: manual check for the OS reveal hook (no scan needed).</summary>
    private static int RunReveal(string[] args)
    {
        if (args.Length != 1)
        {
            Console.WriteLine("Usage: ballast reveal <path>");
            return 2;
        }

        if (PlatformServices.Instance.RevealInShell(args[0]))
        {
            Console.WriteLine($"Revealed: {args[0]}");
            return 0;
        }

        Console.WriteLine($"Could not reveal: {args[0]} (missing, relative, or the OS refused)");
        return 1;
    }

    private static int RunScan(string[] args)
    {
        string? path = null;
        string? outPath = null;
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
                case "--out":
                    if (i + 1 >= args.Length || args[i + 1].StartsWith('-'))
                    {
                        return BadUsage("--out requires a file path.");
                    }
                    outPath = args[++i];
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
        ScanResult result;
        using (var display = new ScanProgressDisplay(stopwatch))
        {
            result = Scanner.Scan(fileSystem, path, new ScannerOptions { WorkerCount = workers }, display, cts.Token);
        }
        stopwatch.Stop();

        Console.WriteLine();
        PrintNode(result.Root, indent: 0, remainingDepth: showAll ? int.MaxValue : depth);

        var stats = result.Statistics;
        Console.WriteLine();
        Console.WriteLine(
            $"Scanned in {stopwatch.Elapsed.TotalSeconds.ToString("0.0#", CultureInfo.InvariantCulture)} s: " +
            $"{stats.Files} files, {stats.Directories} directories, " +
            $"{stats.ReparsePoints} reparse points (not followed), {stats.Errors} errors");
        Console.WriteLine($"Total size: {DisplayFormat.FormatSize(result.Root.TotalSize)}");

        if (result.Cancelled)
        {
            Console.WriteLine(
                $"Scan was cancelled after {ScanProgressDisplay.FormatElapsed(stopwatch.Elapsed)} - partial totals cover completed parts only; " +
                $"{stats.Errors} entries skipped.");
        }

        if (outPath is not null)
        {
            var report = ScanReport.FromResult(result, path, DateTimeOffset.UtcNow);
            try
            {
                using var stream = new FileStream(outPath, FileMode.Create, FileAccess.Write);
                report.Save(stream);
                Console.WriteLine($"Report saved: {outPath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to write report to {outPath}: {ex.Message}");
                return 1;
            }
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

    private static int RunSuggest(string[] args)
    {
        string? path = null;
        var workers = 0;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--workers":
                    if (!TryNextInt(args, ref i, out workers))
                    {
                        return BadSuggestUsage("--workers requires a number.");
                    }

                    break;
                default:
                    if (args[i].StartsWith('-'))
                    {
                        return BadSuggestUsage($"Unknown option '{args[i]}'.");
                    }

                    if (path is not null)
                    {
                        return BadSuggestUsage("Multiple paths given.");
                    }

                    path = args[i];
                    break;
            }
        }

        if (path is null)
        {
            return BadSuggestUsage("Missing <path>.");
        }

        // Rules load before anything else: a malformed rule set must fail startup loudly.
        IReadOnlyList<CleanupRule> rules;
        try
        {
            rules = RuleSetLoader.LoadEmbedded();
        }
        catch (RuleSetException ex)
        {
            Console.WriteLine($"Rule set error: {ex.Message}");
            return 3;
        }

        try
        {
            path = Path.GetFullPath(path);
        }
        catch
        {
            // Keep the raw path; the existence check below will reject nonsense.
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
            e.Cancel = true;
            cts.Cancel();
        };

        Console.WriteLine($"Scanning {path} with {(workers > 0 ? workers : Environment.ProcessorCount)} workers...");
        ScanResult result;
        using (var display = new ScanProgressDisplay(Stopwatch.StartNew()))
        {
            result = Scanner.Scan(fileSystem, path, new ScannerOptions { WorkerCount = workers }, display, cts.Token);
        }

        Console.WriteLine();
        if (result.Cancelled)
        {
            Console.WriteLine("Scan was cancelled — suggestions cover completed parts only.");
        }

        var protectedPaths = PlatformServices.Instance.GetProtectedPaths();
        var suggestions = RuleEngine.Evaluate(result.Root, rules, DateTimeOffset.UtcNow, protectedPaths);

        Console.WriteLine($"Suggestions for {path}:");
        Console.WriteLine();
        var grandTotal = 0L;
        var grandItems = 0;
        foreach (var suggestion in suggestions)
        {
            grandTotal += suggestion.TotalBytes;
            grandItems += suggestion.Items.Count;
            Console.WriteLine(
                $"[{suggestion.Rule.Risk.ToString().ToLowerInvariant()}] {suggestion.Rule.Description} — " +
                $"{suggestion.Items.Count.ToString("N0", CultureInfo.InvariantCulture)} item(s), " +
                $"{FormatSize(suggestion.TotalBytes)}");
            Console.WriteLine($"  why: {suggestion.Explanation}");
            const int MaxPrintedItems = 20;
            foreach (var item in suggestion.Items.Take(MaxPrintedItems))
            {
                var evidence = item.IsDirectory && item.EvidenceCount > 0
                    ? $" ({item.EvidenceCount.ToString("N0", CultureInfo.InvariantCulture)} files inside)"
                    : "";
                Console.WriteLine($"    {(item.IsDirectory ? "[folder]" : "[file]  ")} {item.FullPath} — {FormatSize(item.Bytes)}{evidence}");
            }

            if (suggestion.Items.Count > MaxPrintedItems)
            {
                Console.WriteLine(
                    $"    ... and {(suggestion.Items.Count - MaxPrintedItems).ToString("N0", CultureInfo.InvariantCulture)} more");
            }

            Console.WriteLine();
        }

        if (suggestions.Count == 0)
        {
            Console.WriteLine("  (no rule-based suggestions)");
            Console.WriteLine();
        }

        Console.WriteLine(
            $"Total: {grandItems.ToString("N0", CultureInfo.InvariantCulture)} item(s), {FormatSize(grandTotal)} " +
            "across the rules above. This command only reports — nothing is deleted.");
        return 0;
    }

    private static int BadSuggestUsage(string message)
    {
        Console.WriteLine(message);
        Console.WriteLine("Usage: ballast suggest <path> [--workers N]");
        return 2;
    }

    /// <summary>Dry-run preview of the cleanup queue over a saved report (slice 08). No deletion.</summary>
    private static int RunClean(string[] args)
    {
        string? reportPath = null;
        var dryRun = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--dry-run":
                    dryRun = true;
                    break;
                default:
                    if (args[i].StartsWith('-'))
                    {
                        return BadCleanUsage($"Unknown option '{args[i]}'.");
                    }

                    if (reportPath is not null)
                    {
                        return BadCleanUsage("Multiple report paths given.");
                    }

                    reportPath = args[i];
                    break;
            }
        }

        if (reportPath is null)
        {
            return BadCleanUsage("Missing <report.json> path.");
        }

        if (!dryRun)
        {
            Console.WriteLine("Real deletion from the CLI is not supported in this version — use --dry-run for a preview.");
            return 2;
        }

        ScanReport report;
        try
        {
            using var stream = new FileStream(reportPath, FileMode.Open, FileAccess.Read);
            report = ScanReport.Load(stream);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to read report {reportPath}: {ex.Message}");
            return 1;
        }

        IReadOnlyList<CleanupRule> rules;
        try
        {
            rules = RuleSetLoader.LoadEmbedded();
        }
        catch (RuleSetException ex)
        {
            Console.WriteLine($"Rule set error: {ex.Message}");
            return 3;
        }

        var root = report.ToTree();
        var suggestions = RuleEngine.Evaluate(root, rules, DateTimeOffset.UtcNow, PlatformServices.Instance.GetProtectedPaths());

        // Deduplicated queue over ALL suggestion items (the CLI dry-run reviews everything).
        var suggestionsByItem = new List<(CleanupRule Rule, SuggestionItem Item)>();
        foreach (var suggestion in suggestions)
        {
            foreach (var item in suggestion.Items)
            {
                suggestionsByItem.Add((suggestion.Rule, item));
            }
        }

        var entries = suggestionsByItem.Select(pair => new CleanupEntry(
                FullPath: pair.Item.FullPath,
                IsDirectory: pair.Item.IsDirectory,
                Bytes: pair.Item.Bytes,
                RuleId: pair.Rule.Id,
                RuleDescription: pair.Rule.Description,
                Risk: pair.Rule.Risk,
                ModifiedUtc: pair.Item.Evidence.Count > 0
                    ? pair.Item.Evidence.Max(e => e.ModifiedUtc)
                    : DateTimeOffset.MinValue))
            .ToList();

        var queue = CleanupQueueBuilder.Build(entries);
        var totals = CleanupTotals.Compute(queue);

        Console.WriteLine($"Cleanup queue preview for {report.RootPath} (dry-run — nothing is deleted):");
        Console.WriteLine();
        Console.WriteLine($"  {totals.TotalCount.ToString("N0", CultureInfo.InvariantCulture)} item(s), {FormatSize(totals.TotalBytes)}");
        Console.WriteLine($"  breakdown: {totals.BreakdownText}");
        Console.WriteLine();
        foreach (var group in queue.GroupBy(e => (e.RuleId, e.RuleDescription)).OrderBy(g => g.Key.RuleId, StringComparer.Ordinal))
        {
            var groupBytes = group.Sum(e => e.Bytes);
            Console.WriteLine(
                $"  [{group.Key.RuleId}] {group.Key.RuleDescription} — {group.Count().ToString("N0", CultureInfo.InvariantCulture)} item(s), {FormatSize(groupBytes)}");
        }

        // Quota pre-check preview (decision-style section split): oversized items would be
        // permanently deleted and require their own explicit confirm in the app.
        var oversized = TrashQuotaEvaluator.Evaluate(queue, volumeRoot => PlatformServices.Instance.GetTrashQuota(volumeRoot))
            .Where(v => v.Permanent)
            .ToList();
        if (oversized.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine(
                $"  Permanent-deletion section: {oversized.Count.ToString("N0", CultureInfo.InvariantCulture)} item(s) do not fit in the recycle bin " +
                $"({FormatSize(oversized.Sum(v => v.Entry.Bytes))}) — flagged \"will be PERMANENTLY deleted\" and requiring a separate confirm.");
        }

        Console.WriteLine();
        Console.WriteLine("This command only previews. Real deletion happens in the app after review + confirm.");
        return 0;
    }

    private static int BadCleanUsage(string message)
    {
        Console.WriteLine(message);
        Console.WriteLine("Usage: ballast clean <report.json> --dry-run");
        return 2;
    }

    private static int BadUsage(string message)
    {
        Console.WriteLine(message);
        Console.WriteLine("Usage: ballast scan <path> [--workers N] [--depth N] [--all] [--out report.json]");
        Console.WriteLine("       ballast bench <path> [--workers N]");
        return 2;
    }

    private static int RunBench(string[] args)
    {
        string? path = null;
        int? workers = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--workers":
                    if (!TryNextInt(args, ref i, out var value) || value < 1)
                    {
                        return BadUsage("--workers requires a positive number.");
                    }
                    workers = value;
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

        var workerCounts = workers is not null
            ? [workers.Value]
            : new[] { 1, 4, Environment.ProcessorCount }.Distinct().Order().ToArray();

        Console.WriteLine($"Bench: scanning {path} (results discarded), single run per worker count.");
        Console.WriteLine("Note: runs share the OS file cache; later runs may benefit from warm cache.");

        var rows = new List<(int Workers, long Files, long Bytes, double ElapsedSeconds, long Errors)>();
        foreach (var count in workerCounts)
        {
            Console.WriteLine($"  Running scan with {count} workers...");
            var stopwatch = Stopwatch.StartNew();
            var result = Scanner.Scan(fileSystem, path, new ScannerOptions { WorkerCount = count });
            stopwatch.Stop();
            rows.Add((count, result.Statistics.Files, result.Root.TotalSize, stopwatch.Elapsed.TotalSeconds, result.Statistics.Errors));
        }

        Console.WriteLine();
        Console.WriteLine("workers      files     MB/s   files/s   elapsed");
        foreach (var row in rows)
        {
            var mbPerSecond = row.ElapsedSeconds > 0 ? row.Bytes / 1_000_000 / row.ElapsedSeconds : 0;
            var filesPerSecond = row.ElapsedSeconds > 0 ? row.Files / row.ElapsedSeconds : 0;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{row.Workers,7}  {row.Files,10:N0}  {mbPerSecond,7:0.#}  {filesPerSecond,9:N0}  {row.ElapsedSeconds,7:0.0}s"));
        }

        var totalErrors = rows.Sum(r => r.Errors);
        if (totalErrors > 0)
        {
            Console.WriteLine($"Skipped entries during bench runs: {totalErrors}");
        }

        return 0;
    }

    private static int RunReport(string[] args)
    {
        string? reportPath = null;
        var top = 20;
        var filterExpressions = new List<string>();

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--top":
                    if (!TryNextInt(args, ref i, out top) || top < 1)
                    {
                        return BadReportUsage("--top requires a positive number.");
                    }

                    break;
                case "--filter":
                    if (i + 1 >= args.Length)
                    {
                        return BadReportUsage("--filter requires an expression (e.g. size>=100MB).");
                    }

                    filterExpressions.Add(args[++i]);
                    break;
                default:
                    if (args[i].StartsWith('-'))
                    {
                        return BadReportUsage($"Unknown option '{args[i]}'.");
                    }

                    if (reportPath is not null)
                    {
                        return BadReportUsage("Multiple report paths given.");
                    }

                    reportPath = args[i];
                    break;
            }
        }

        if (reportPath is null)
        {
            return BadReportUsage("Missing <report.json> path.");
        }

        NodeFilter filter;
        try
        {
            filter = FilterParser.Parse(filterExpressions);
        }
        catch (FormatException ex)
        {
            Console.WriteLine(ex.Message);
            return 2;
        }

        ScanReport report;
        try
        {
            using var stream = new FileStream(reportPath, FileMode.Open, FileAccess.Read);
            report = ScanReport.Load(stream);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to read report {reportPath}: {ex.Message}");
            return 1;
        }

        var root = report.ToTree();
        var asOf = DateTimeOffset.UtcNow;

        Console.WriteLine(
            $"Report {reportPath}: root {report.RootPath}, " +
            $"{report.Statistics.Files} files, generated {report.GeneratedUtc.ToLocalTime():yyyy-MM-dd HH:mm}" +
            (report.Cancelled ? " (cancelled scan — partial totals)" : ""));
        Console.WriteLine(filter.IsEmpty ? "Filter: (none)" : $"Filter: {DescribeFilter(filter)}");
        Console.WriteLine();

        PrintTopTable("files", LargestQuery.TopFiles(root, top, filter, asOf), top);
        var fileTotals = LargestQuery.FileTotals(root, filter, asOf);
        Console.WriteLine(
            $"Files matching filter: {fileTotals.Count.ToString("N0", CultureInfo.InvariantCulture)} " +
            $"({FormatSize(fileTotals.Bytes)})");
        Console.WriteLine();

        PrintTopTable("folders", LargestQuery.TopFolders(root, top, filter, asOf), top);
        var folderTotals = LargestQuery.FolderTotals(root, filter, asOf);
        Console.WriteLine(
            $"Folders matching filter: {folderTotals.Count.ToString("N0", CultureInfo.InvariantCulture)} " +
            $"({FormatSize(folderTotals.Bytes)})");

        return 0;
    }

    private static void PrintTopTable(string kind, IReadOnlyList<SizeNode> rows, int top)
    {
        Console.WriteLine($"Top {Math.Min(top, Math.Max(rows.Count, 1))} {kind} (size desc):");
        var rank = 1;
        foreach (var node in rows)
        {
            var modified = node.ModifiedUtc == DateTimeOffset.MinValue
                ? "-"
                : node.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            Console.WriteLine(
                string.Create(CultureInfo.InvariantCulture,
                    $"{rank,4}  {FormatSize(node.TotalSize),9}  {modified}  {node.FullPath}"));
            rank++;
        }

        if (rows.Count == 0)
        {
            Console.WriteLine("  (nothing matches)");
        }
    }

    private static string DescribeFilter(NodeFilter filter)
    {
        var parts = new List<string>();
        if (filter.Extension is { } extension)
        {
            parts.Add($"ext={extension.TrimStart('.')}");
        }

        if (filter.MinSize is { } minSize)
        {
            parts.Add($"size>={FormatSize(minSize)}");
        }

        if (filter.MinAge is { } minAge)
        {
            parts.Add($"age>={minAge.TotalDays.ToString("0.#", CultureInfo.InvariantCulture)}d");
        }

        return string.Join(", ", parts);
    }

    private static int BadReportUsage(string message)
    {
        Console.WriteLine(message);
        Console.WriteLine("Usage: ballast report <report.json> [--top N] [--filter size>=100MB --filter ext=mp4 --filter age>=30d]");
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

    internal static string FormatSize(long bytes) => DisplayFormat.FormatSize(bytes);
}
