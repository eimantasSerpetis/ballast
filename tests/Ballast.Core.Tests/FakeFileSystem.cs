using System.IO;
using Ballast.Core.FileSystem;

namespace Ballast.Core.Tests;

/// <summary>
/// In-memory fake filesystem for scanner tests. Windows-style paths, reparse-point
/// and access-denied knobs. Reparse directories may carry children (as a real junction
/// would show its target's contents) so tests can catch scanners that follow them.
/// </summary>
public sealed class FakeFileSystem : IFileSystem
{
    private sealed class Node
    {
        public required string Name { get; init; }
        public required string FullPath { get; init; }
        public bool IsDirectory { get; init; }
        public long Length { get; set; }
        public bool IsReparsePoint { get; set; }
        public bool Denied { get; set; }

        /// <summary>Still listed in its parent, but reads of it return NotFound (vanished mid-scan).</summary>
        public bool Missing { get; set; }
        public Dictionary<string, Node> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly Node _root = new() { Name = "", FullPath = "", IsDirectory = true };
    private readonly DateTimeOffset _fixedTime = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Optional hook invoked before each directory read; lets tests block or observe reads.</summary>
    public Action<string>? OnReadDirectory { get; set; }

    public void AddFile(string path, long length)
    {
        var segments = Split(path);
        var parent = EnsureDirectory(Join(segments[..^1]));
        var name = segments[^1];
        parent.Children[name] = new Node
        {
            Name = name,
            FullPath = JoinPath(parent.FullPath, name),
            IsDirectory = false,
            Length = length,
        };
    }

    public void AddDirectory(string path) => EnsureDirectory(path);

    /// <summary>Adds a junction/symlink directory. Children may be added afterwards to mimic the target.</summary>
    public void AddReparseDirectory(string path)
    {
        var node = EnsureDirectory(path);
        node.IsReparsePoint = true;
    }

    /// <summary>Adds a file that is itself a reparse point (symlinked file).</summary>
    public void AddReparseFile(string path, long length)
    {
        AddFile(path, length);
        var segments = Split(path);
        var parent = Find(Join(segments[..^1]));
        parent!.Children[segments[^1]]!.IsReparsePoint = true;
    }

    public void Deny(string path) => EnsureDirectory(path).Denied = true;

    /// <summary>Keeps the entry listed in its parent but makes reading it fail as NotFound.</summary>
    public void MakeMissing(string path) => EnsureDirectory(path).Missing = true;

    public void Remove(string path)
    {
        var segments = Split(path);
        var parent = Find(Join(segments[..^1]));
        parent?.Children.Remove(segments[^1]);
    }

    public bool DirectoryExists(string path) => Find(path) is { IsDirectory: true };

    public bool FileExists(string path) => Find(path) is { IsDirectory: false } node && !node.Missing;

    public DirectoryReadResult ReadDirectory(string path)
    {
        OnReadDirectory?.Invoke(path);

        var node = Find(path);
        if (node is null || node.Missing)
        {
            return DirectoryReadResult.Failure(DirectoryReadStatus.NotFound, $"Fake path not found: {path}");
        }
        if (!node.IsDirectory)
        {
            return DirectoryReadResult.Failure(DirectoryReadStatus.NotADirectory, $"Fake path is a file: {path}");
        }
        if (node.Denied)
        {
            return DirectoryReadResult.Failure(DirectoryReadStatus.AccessDenied, $"Access denied: {path}");
        }

        var entries = node.Children.Values
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => new FileEntryInfo(
                FullPath: c.FullPath,
                Name: c.Name,
                IsDirectory: c.IsDirectory,
                Length: c.Length,
                IsReparsePoint: c.IsReparsePoint,
                Attributes: FileAttributes.Normal | (c.IsDirectory ? FileAttributes.Directory : 0),
                CreatedUtc: _fixedTime,
                ModifiedUtc: _fixedTime))
            .ToList();

        return DirectoryReadResult.Success(entries);
    }

    private static string[] Split(string path) =>
        path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);

    private static string Join(string[] segments) => string.Join('\\', segments);

    private static string JoinPath(string parent, string name) =>
        parent.Length == 0 ? name : parent + "\\" + name;

    private Node EnsureDirectory(string path)
    {
        var node = _root;
        foreach (var segment in Split(path))
        {
            if (!node.Children.TryGetValue(segment, out var child))
            {
                child = new Node
                {
                    Name = segment,
                    FullPath = JoinPath(node.FullPath, segment),
                    IsDirectory = true,
                };
                node.Children.Add(segment, child);
            }

            if (!child.IsDirectory)
            {
                throw new InvalidOperationException($"'{segment}' in '{path}' is a file, not a directory.");
            }

            node = child;
        }

        return node;
    }

    private Node? Find(string path)
    {
        var node = _root;
        foreach (var segment in Split(path))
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
