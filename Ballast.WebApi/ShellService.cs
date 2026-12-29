using Ballast.Core.FileSystem;
using Ballast.Core.Platform;

namespace Ballast.WebApi;

public enum RevealStatus
{
    /// <summary>Handed to the OS file manager (204).</summary>
    Opened,

    /// <summary>Relative or malformed path (400).</summary>
    InvalidPath,

    /// <summary>No file or folder exists at that path (404).</summary>
    NotFound,

    /// <summary>The OS refused to open the file manager (502).</summary>
    Failed,
}

public sealed record RevealResult(RevealStatus Status, string? Error = null);

/// <summary>
/// Slice 32 (decision 76): "Show in File Explorer" server side. Validation lives here so the
/// route stays thin and the reveal call is testable through the fake platform. The path is
/// only ever handed to <see cref="IPlatformServices.RevealInShell"/> — never a command string.
/// </summary>
public sealed class ShellService(IPlatformServices platform, IFileSystem fs)
{
    public RevealResult Reveal(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new RevealResult(RevealStatus.InvalidPath, "path is required");
        }

        if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0
            || path.Contains('\0')
            || !Path.IsPathFullyQualified(path))
        {
            return new RevealResult(RevealStatus.InvalidPath, "path must be an absolute, valid path");
        }

        if (!fs.DirectoryExists(path) && !fs.FileExists(path))
        {
            return new RevealResult(RevealStatus.NotFound, "path does not exist");
        }

        return platform.RevealInShell(path)
            ? new RevealResult(RevealStatus.Opened)
            : new RevealResult(RevealStatus.Failed, "could not open File Explorer");
    }
}
