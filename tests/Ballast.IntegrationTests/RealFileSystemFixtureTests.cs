using System.Diagnostics;
using Ballast.Core.FileSystem;
using Ballast.Core.Scanning; using Ballast.Platform;

namespace Ballast.IntegrationTests;

/// <summary>
/// Parity tests for <see cref="RealFileSystem"/> against self-created temp-dir fixtures
/// (never user directories). Creates a junction with mklink; junctions need no elevation.
/// </summary>
public class RealFileSystemFixtureTests
{
    [Fact]
    public void Scan_TempFixtureWithJunction_MatchesExpectedTotals()
    {
        var root = Path.Combine(Path.GetTempPath(), "ballast-it-" + Guid.NewGuid().ToString("N"));
        var junction = Path.Combine(root, "loop");
        try
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "sub"));
            File.WriteAllText(Path.Combine(root, "a.txt"), new string('a', 100));
            File.WriteAllText(Path.Combine(root, "sub", "b.bin"), new string('b', 200));
            Assert.True(CreateJunction(junction, root), "junction creation via mklink /J failed");

            var result = Scanner.Scan(
                RealFileSystem.Instance, root, new ScannerOptions { WorkerCount = 2 });

            Assert.True(result.Completed);
            Assert.Empty(result.Errors);
            Assert.Equal(300, result.Root.TotalSize);

            var link = Assert.Single(result.Root.Children, c => c.Name == "loop");
            Assert.True(link.IsReparsePoint);
            Assert.Empty(link.Children);
            Assert.Equal(1, result.Statistics.ReparsePoints);

            var sub = Assert.Single(result.Root.Children, c => c.Name == "sub");
            Assert.Equal(200, sub.TotalSize);
        }
        finally
        {
            // Remove the junction first so the recursive delete cannot follow it.
            try { Directory.Delete(junction, recursive: false); } catch { /* best effort */ }
            try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void ReadDirectory_HiddenAndSystemEntriesIncluded()
    {
        var root = Path.Combine(Path.GetTempPath(), "ballast-it-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var hidden = Path.Combine(root, "hidden.txt");
            File.WriteAllText(hidden, "x");
            File.SetAttributes(hidden, FileAttributes.Hidden);

            var result = RealFileSystem.Instance.ReadDirectory(root);

            Assert.Equal(DirectoryReadStatus.Success, result.Status);
            Assert.Contains(result.Entries, e => e.Name == "hidden.txt");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void ReadDirectory_MissingPath_ReturnsNotFound_NotThrow()
    {
        var result = RealFileSystem.Instance.ReadDirectory(
            Path.Combine(Path.GetTempPath(), "ballast-it-does-not-exist-" + Guid.NewGuid().ToString("N")));

        Assert.Equal(DirectoryReadStatus.NotFound, result.Status);
        Assert.Empty(result.Entries);
    }

    [Fact]
    public void ReadDirectory_FilePath_ReturnsNotADirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "ballast-it-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var file = Path.Combine(root, "f.txt");
            File.WriteAllText(file, "x");

            var result = RealFileSystem.Instance.ReadDirectory(file);

            Assert.Equal(DirectoryReadStatus.NotADirectory, result.Status);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
        }
    }

    private static bool CreateJunction(string linkPath, string targetPath)
    {
        using var process = Process.Start(new ProcessStartInfo(
            "cmd.exe", $"/c mklink /J \"{linkPath}\" \"{targetPath}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        });
        process?.WaitForExit(10_000);
        return process is { ExitCode: 0 };
    }
}
