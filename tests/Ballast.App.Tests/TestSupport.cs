using Ballast.App.ViewModels;
using Ballast.Core.Cleanup;
using Ballast.Core.FileSystem;
using Ballast.Core.Platform;
using Ballast.Core.Scanning;

namespace Ballast.App.Tests;

/// <summary>
/// Scriptable platform-services fake for view-model tests: trash moves, restores,
/// permanent deletes and quotas are recorded or delegated to injected handlers.
/// </summary>
internal sealed class FakePlatformServices(params DriveModel[] drives) : IPlatformServices, IProtectedPathSource
{
    public IReadOnlyList<string> Protected { get; set; } = [];

    /// <summary>Quick-target chips returned by <see cref="GetQuickTargets"/> (decision 47).</summary>
    public List<QuickTarget> QuickTargets { get; set; } = [];

    /// <summary>Mutable drive list so tests can simulate drives appearing/disappearing between scans.</summary>
    public List<DriveModel> Drives { get; set; } = [.. drives];

    public Func<string, TrashQuota?>? QuotaForVolume { get; set; }

    /// <summary>Overrides the trash move result per path; default moves to a fake bin path.</summary>
    public Func<string, TrashMoveResultItem>? MoveHandler { get; set; }

    public Func<string, RestoreResult>? RestoreHandler { get; set; }

    public bool PermanentDeleteSucceeds { get; set; } = true;

    public List<string> TrashedPaths { get; } = [];

    public List<string> RestoreRequests { get; } = [];

    public List<string> PermanentDeletes { get; } = [];

    public IReadOnlyList<DriveModel> GetDrives() => Drives;

    public IReadOnlyList<QuickTarget> GetQuickTargets() => QuickTargets;

    public bool SupportsTrash => true;

    public TrashQuota? GetTrashQuota(string volumeRoot) => QuotaForVolume?.Invoke(volumeRoot);

    public IReadOnlyList<TrashMoveResultItem> MoveToTrash(IReadOnlyList<string> paths) =>
        [.. paths.Select(path =>
        {
            TrashedPaths.Add(path);
            return MoveHandler?.Invoke(path) ?? TrashMoveResultItem.Ok(path, @"\\FAKE-BIN\" + path);
        })];

    public RestoreResult RestoreFromTrash(string trashDestination)
    {
        RestoreRequests.Add(trashDestination);
        return RestoreHandler?.Invoke(trashDestination) ?? new RestoreResult(trashDestination, trashDestination.Replace("\\\\FAKE-BIN\\", "C:\\"), null);
    }

    public PermanentDeleteResult PermanentDelete(string path)
    {
        PermanentDeletes.Add(path);
        return new PermanentDeleteResult(path, PermanentDeleteSucceeds, PermanentDeleteSucceeds ? null : "fake delete failure");
    }

    public IReadOnlyList<string> GetProtectedPaths() => Protected;

    public bool IsProtected(string path) => ProtectedPathCheck.IsProtected(path, Protected);
}

internal sealed class ImmediateDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

internal static class ScanResultFactory
{
    public static ScanResult Create(string rootPath, long files, long directories, long errors, bool cancelled = false) => new()
    {
        Root = new SizeNode
        {
            Name = rootPath,
            FullPath = rootPath,
            IsDirectory = true,
        },
        Errors = [],
        Statistics = new ScanStatistics(files, directories, 0, errors),
        Cancelled = cancelled,
    };
}

/// <summary>Fixed timestamp applied to every entry unless overridden per file.</summary>
internal static class TreeFake
{
    public static readonly DateTimeOffset Time = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

    /// <summary>Minimal in-memory filesystem; builds real scan trees via <see cref="Scanner"/>.</summary>
    public sealed class FileSystem : IFileSystem
    {
        private sealed class Node
        {
            public required string Name { get; init; }
            public string FullPath { get; set; } = "";
            public bool IsDirectory { get; init; }
            public long Length { get; set; }
            public DateTimeOffset Modified { get; set; } = Time;
            public Dictionary<string, Node> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
        }

        private readonly Node _root = new() { Name = "", IsDirectory = true };

        public FileSystem AddFile(string path, long length, DateTimeOffset? modified = null)
        {
            var parent = EnsureDirectory(Segments(path)[..^1]);
            var name = Segments(path)[^1];
            var node = new Node
            {
                Name = name,
                FullPath = Join(parent.FullPath, name),
                IsDirectory = false,
                Length = length,
                Modified = modified ?? Time,
            };
            parent.Children[name] = node;
            return this;
        }

        public FileSystem AddDirectory(string path)
        {
            EnsureDirectory(Segments(path));
            return this;
        }

        public bool DirectoryExists(string path) => Find(Segments(path))?.IsDirectory == true;

        public bool FileExists(string path) => Find(Segments(path)) is { IsDirectory: false };

        public DirectoryReadResult ReadDirectory(string path)
        {
            var node = Find(Segments(path));
            if (node is null || !node.IsDirectory)
            {
                return DirectoryReadResult.Failure(DirectoryReadStatus.NotFound, $"not found: {path}");
            }

            var entries = node.Children.Values
                .OrderBy(c => c.Name, StringComparer.Ordinal)
                .Select(c => new FileEntryInfo(
                    FullPath: c.FullPath,
                    Name: c.Name,
                    IsDirectory: c.IsDirectory,
                    Length: c.Length,
                    IsReparsePoint: false,
                    Attributes: System.IO.FileAttributes.Normal,
                    CreatedUtc: c.Modified,
                    ModifiedUtc: c.Modified))
                .ToList();
            return DirectoryReadResult.Success(entries);
        }

        private static string[] Segments(string path) =>
            path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);

        private static string Join(string parent, string name) =>
            parent.Length == 0 ? name : parent + "\\" + name;

        private Node EnsureDirectory(string[] segments)
        {
            var node = _root;
            foreach (var segment in segments)
            {
                if (!node.Children.TryGetValue(segment, out var child))
                {
                    child = new Node
                    {
                        Name = segment,
                        FullPath = Join(node.FullPath, segment),
                        IsDirectory = true,
                    };
                    node.Children[segment] = child;
                }

                node = child;
            }

            return node;
        }

        private Node? Find(string[] segments)
        {
            var node = _root;
            foreach (var segment in segments)
            {
                if (!node.Children.TryGetValue(segment, out var child))
                {
                    return null;
                }

                node = child;
            }

            return node;
        }
    }

    /// <summary>Scans the fake filesystem synchronously and returns the real result tree.</summary>
    public static ScanResult Scan(FileSystem fileSystem, string root) =>
        Scanner.Scan(fileSystem, root);
}
