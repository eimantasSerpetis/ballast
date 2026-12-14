using Ballast.Core.FileSystem;

namespace Ballast.WebApi.Tests;

/// <summary>Minimal in-memory filesystem (Windows-style paths) for scanner-backed tests.</summary>
public sealed class FakeFs : IFileSystem
{
    private readonly Dictionary<string, List<FileEntryInfo>> _directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _denied = new(StringComparer.OrdinalIgnoreCase);

    private static string KeyOf(string path) => path.TrimEnd('\\', '/');

    public void AddFile(string path, long length, DateTimeOffset modifiedUtc = default)
    {
        var (dir, name) = Split(path);
        Ensure(dir).Add(Entry(dir, name, isDirectory: false, length, isReparsePoint: false, modifiedUtc));
    }

    public void AddDirectory(string path, DateTimeOffset modifiedUtc = default)
    {
        var (dir, name) = Split(path);
        Ensure(dir).Add(Entry(dir, name, isDirectory: true, 0, isReparsePoint: false, modifiedUtc));
        Ensure(path);
    }

    public void AddReparseDirectory(string path)
    {
        var (dir, name) = Split(path);
        Ensure(dir).Add(Entry(dir, name, isDirectory: true, 0, isReparsePoint: true, default));
        Ensure(path);
    }

    /// <summary>Removes the directory so reads of it fail as NotFound (vanished mid-scan).</summary>
    public void RemoveDir(string path) => _directories.Remove(KeyOf(path));

    /// <summary>Registers an existing directory whose reads fail as AccessDenied (locked folder).</summary>
    public void AddAccessDeniedDirectory(string path)
    {
        var (dir, name) = Split(path);
        Ensure(dir).Add(Entry(dir, name, isDirectory: true, 0, isReparsePoint: false, default));
        Ensure(path);
        _denied.Add(KeyOf(path));
    }

    public bool DirectoryExists(string path) => _directories.ContainsKey(KeyOf(path));

    public bool FileExists(string path)
    {
        var (dir, name) = Split(path);
        return _directories.TryGetValue(KeyOf(dir), out var entries)
            && entries.Any(e => !e.IsDirectory && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Removes the file entry so reads of its parent no longer list it (vanished).</summary>
    public void RemoveFile(string path)
    {
        var (dir, name) = Split(path);
        _directories.TryGetValue(KeyOf(dir), out var entries);
        entries?.RemoveAll(e => !e.IsDirectory && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public DirectoryReadResult ReadDirectory(string path)
    {
        if (!_directories.TryGetValue(KeyOf(path), out var entries))
        {
            return DirectoryReadResult.Failure(DirectoryReadStatus.NotFound, "not found");
        }

        if (_denied.Contains(KeyOf(path)))
        {
            return DirectoryReadResult.Failure(DirectoryReadStatus.AccessDenied, "access denied");
        }

        return DirectoryReadResult.Success(entries);
    }

    private List<FileEntryInfo> Ensure(string path)
    {
        var key = KeyOf(path);
        if (!_directories.TryGetValue(key, out var list))
        {
            list = [];
            _directories[key] = list;
        }

        return list;
    }

    private static FileEntryInfo Entry(string dir, string name, bool isDirectory, long length, bool isReparsePoint, DateTimeOffset modifiedUtc) =>
        new(
            FullPath: Join(dir, name),
            Name: name,
            IsDirectory: isDirectory,
            Length: length,
            IsReparsePoint: isReparsePoint,
            Attributes: isReparsePoint ? FileAttributes.ReparsePoint : FileAttributes.Normal,
            CreatedUtc: default,
            ModifiedUtc: modifiedUtc);

    private static (string Dir, string Name) Split(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var index = trimmed.LastIndexOfAny(['\\', '/']);
        return index < 0 ? ("", trimmed) : (trimmed[..index], trimmed[(index + 1)..]);
    }

    private static string Join(string dir, string name) => dir.Length == 0 ? name : $"{dir}\\{name}";
}
