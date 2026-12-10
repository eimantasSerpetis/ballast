using System.Collections.Concurrent;
using Ballast.Core.FileSystem;

namespace Ballast.Core.Scanning;

public sealed record ScannerOptions
{
    /// <summary>Worker count for the parallel directory queue. 0 means one worker per CPU core.</summary>
    public int WorkerCount { get; init; }

    public static ScannerOptions Default { get; } = new();
}

public enum ScanErrorKind
{
    AccessDenied,
    NotFound,
    NotADirectory,
    Other,
}

public sealed record ScanError(string Path, ScanErrorKind Kind, string? Message);

public sealed record ScanStatistics(long Files, long Directories, long ReparsePoints, long Errors);

public sealed class ScanResult
{
    public required SizeNode Root { get; init; }
    public required IReadOnlyList<ScanError> Errors { get; init; }
    public required ScanStatistics Statistics { get; init; }
    public required bool Cancelled { get; init; }

    /// <summary>True when every node of the tree finished aggregating (false after cancellation).</summary>
    public bool Completed => Root.IsComplete;
}

/// <summary>
/// Parallel, cancellable, read-only directory scanner over <see cref="IFileSystem"/>.
/// Concurrency is a bounded worker pool consuming a directory queue; reparse points are
/// recorded but never followed; enumeration errors are collected and the scan continues.
/// </summary>
public static class Scanner
{
    public static ScanResult Scan(
        IFileSystem fileSystem,
        string rootPath,
        ScannerOptions? options = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        options ??= ScannerOptions.Default;
        var workerCount = options.WorkerCount > 0 ? options.WorkerCount : Environment.ProcessorCount;
        if (workerCount < 1)
        {
            workerCount = 1;
        }

        var session = new ScanSession(fileSystem, progress, cancellationToken);
        return session.Run(rootPath, workerCount);
    }

    private sealed class ScanSession(IFileSystem fileSystem, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        private readonly ConcurrentQueue<(SizeNode Node, string Path)> _queue = new();
        private readonly ConcurrentBag<ScanError> _errors = [];
        private long _files;
        private long _bytes;
        private long _directories;
        private long _pendingDirectories;
        private long _reparsePoints;
        private int _rootComplete;

        public ScanResult Run(string rootPath, int workerCount)
        {
            var root = new SizeNode { Name = rootPath, FullPath = rootPath, IsDirectory = true };

            if (!fileSystem.DirectoryExists(rootPath))
            {
                _errors.Add(new ScanError(rootPath, ScanErrorKind.NotFound, "Root directory does not exist."));
                root.HasErrors = true;
                root.IsComplete = true;
                return BuildResult(root, cancelled: cancellationToken.IsCancellationRequested);
            }

            EnqueueDirectory(root, rootPath);

            var workers = new Task[workerCount];
            for (var i = 0; i < workerCount; i++)
            {
                workers[i] = Task.Run(WorkerLoop, CancellationToken.None);
            }

            Task.WaitAll(workers);

            return BuildResult(root, cancelled: cancellationToken.IsCancellationRequested);
        }

        private void WorkerLoop()
        {
            SpinWait spin = new();
            while (true)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                if (_queue.TryDequeue(out var item))
                {
                    Interlocked.Decrement(ref _pendingDirectories);
                    Process(item.Node, item.Path);
                    spin.Reset();
                    continue;
                }

                if (Volatile.Read(ref _rootComplete) != 0)
                {
                    return;
                }

                spin.SpinOnce();
            }
        }

        private void Process(SizeNode node, string path)
        {
            DirectoryReadResult read;
            try
            {
                read = fileSystem.ReadDirectory(path);
            }
            catch (Exception ex)
            {
                // IFileSystem implementations must not throw, but a scan must never crash on one.
                read = DirectoryReadResult.Failure(DirectoryReadStatus.Error, ex.Message);
            }

            if (read.Status != DirectoryReadStatus.Success)
            {
                var kind = read.Status switch
                {
                    DirectoryReadStatus.NotFound => ScanErrorKind.NotFound,
                    DirectoryReadStatus.AccessDenied => ScanErrorKind.AccessDenied,
                    DirectoryReadStatus.NotADirectory => ScanErrorKind.NotADirectory,
                    _ => ScanErrorKind.Other,
                };
                _errors.Add(new ScanError(path, kind, read.ErrorMessage));
                node.HasErrors = true;
                Complete(node);
                ReportProgress(path);
                return;
            }

            var children = new List<SizeNode>();
            var toEnqueue = new List<(SizeNode Node, string Path)>();
            long fileSize = 0;

            foreach (var entry in read.Entries)
            {
                var child = new SizeNode
                {
                    Name = entry.Name,
                    FullPath = entry.FullPath,
                    IsDirectory = entry.IsDirectory,
                    IsReparsePoint = entry.IsReparsePoint,
                    ModifiedUtc = entry.ModifiedUtc,
                    Parent = node,
                };
                children.Add(child);

                if (!entry.IsDirectory)
                {
                    child.FileSize = entry.Length;
                    child.TotalSize = entry.Length;
                    child.IsComplete = true;
                    fileSize += entry.Length;
                    Interlocked.Increment(ref _files);
                    if (entry.IsReparsePoint)
                    {
                        Interlocked.Increment(ref _reparsePoints);
                    }
                }
                else
                {
                    Interlocked.Increment(ref _directories);
                    if (entry.IsReparsePoint)
                    {
                        // Recorded as a zero-size flagged node; never followed.
                        child.IsComplete = true;
                        child.TotalSize = 0;
                        Interlocked.Increment(ref _reparsePoints);
                    }
                    else
                    {
                        toEnqueue.Add((child, entry.FullPath));
                    }
                }
            }

            // PendingChildren must be final before any child is enqueued, because a
            // completing child decrements it.
            node.FileSize = fileSize;
            node.ChildrenList = children;
            node.PendingChildren = toEnqueue.Count;
            foreach (var (child, childPath) in toEnqueue)
            {
                EnqueueDirectory(child, childPath);
            }

            if (toEnqueue.Count == 0)
            {
                Complete(node);
            }

            if (fileSize > 0)
            {
                Interlocked.Add(ref _bytes, fileSize);
            }

            ReportProgress(path);
        }

        private void EnqueueDirectory(SizeNode node, string path)
        {
            Interlocked.Increment(ref _pendingDirectories);
            _queue.Enqueue((node, path));
        }

        private void ReportProgress(string? currentDirectory)
        {
            progress?.Report(new ScanProgress(
                Files: Interlocked.Read(ref _files),
                Bytes: Interlocked.Read(ref _bytes),
                DirectoriesDiscovered: Interlocked.Read(ref _directories),
                DirectoriesPending: Interlocked.Read(ref _pendingDirectories),
                Errors: _errors.Count,
                CurrentDirectory: currentDirectory));
        }

        /// <summary>Finalizes a node's totals and propagates completion to ancestors.</summary>
        private void Complete(SizeNode node)
        {
            node.TotalSize = node.FileSize + Interlocked.Add(ref node.CompletedChildSize, 0);
            node.IsComplete = true;

            var parent = node.Parent;
            while (parent is not null)
            {
                Interlocked.Add(ref parent.CompletedChildSize, node.TotalSize);
                if (Interlocked.Decrement(ref parent.PendingChildren) != 0)
                {
                    return;
                }

                parent.TotalSize = parent.FileSize + Interlocked.Add(ref parent.CompletedChildSize, 0);
                parent.IsComplete = true;
                node = parent;
                parent = node.Parent;
            }

            // Root completed => every node completed; idle workers observe this and exit.
            Volatile.Write(ref _rootComplete, 1);
        }

        private ScanResult BuildResult(SizeNode root, bool cancelled)
        {
            var errors = _errors.ToArray();
            Array.Sort(errors, static (a, b) => string.CompareOrdinal(a.Path, b.Path));

            ReportProgress(null); // final snapshot: counters frozen, no current directory

            return new ScanResult
            {
                Root = root,
                Errors = errors,
                Statistics = new ScanStatistics(
                    Files: Interlocked.Read(ref _files),
                    Directories: Interlocked.Read(ref _directories),
                    ReparsePoints: Interlocked.Read(ref _reparsePoints),
                    Errors: errors.Length),
                Cancelled = cancelled,
            };
        }
    }
}
