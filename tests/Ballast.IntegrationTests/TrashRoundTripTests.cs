using Ballast.Core.Cleanup;
using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Ballast.Platform;
using Xunit;

namespace Ballast.IntegrationTests;

/// <summary>
/// Fact attribute for the opt-in trash round-trip test, gated on BALLAST_TEST_TRASH.
/// Unlike BALLAST_TEST_REALPATH (read-only by contract), this test is destructive-safe:
/// it deletes only files inside a temp directory it creates itself, and restores them.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class TrashFactAttribute : FactAttribute
{
    public TrashFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BALLAST_TEST_TRASH")))
        {
            Skip = "BALLAST_TEST_TRASH is not set; the destructive-safe trash round-trip is opt-in and skipped.";
        }
    }
}

/// <summary>
/// Real Windows trash round trip on a self-created temp directory: move to bin →
/// origin absent, $R present, $I metadata parses with the real size → restore →
/// origin back with size and mtime preserved → action-log entries match reality.
/// </summary>
public sealed class TrashRoundTripTests
{
    [TrashFact]
    public void MoveToTrash_Then_Restore_RoundTrips()
    {
        var platform = PlatformServices.Instance;
        Assert.True(platform.SupportsTrash, "the trash round-trip needs a platform with a trash layer");

        var workDir = Path.Combine(
            Path.GetTempPath(), $"ballast-trash-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);
        try
        {
            const int fileSize = 1234;
            var origin = Path.Combine(workDir, "sample.txt");
            File.WriteAllBytes(origin, new byte[fileSize]);
            var originalLength = new FileInfo(origin).Length;
            var originalModified = File.GetLastWriteTimeUtc(origin);

            var logPath = Path.Combine(workDir, "actions.jsonl");
            var executor = new CleanupExecutor(
                platform, platform, new ActionLog(logPath));
            var entry = new CleanupEntry(
                origin, IsDirectory: false, originalLength,
                "integration", "Trash round-trip fixture",
                SuggestionRisk.Safe, originalModified);

            // 1. Move to trash.
            var run = executor.DeleteToTrash([entry]);
            var moved = Assert.Single(run.Items);
            Assert.Equal(CleanupItemStatus.DeletedToTrash, moved.Status);
            Assert.False(File.Exists(origin), "the origin file must be gone after MoveToTrash");
            Assert.NotNull(moved.TrashDestination);
            Assert.True(File.Exists(moved.TrashDestination), "the $R file must exist in the recycle bin");

            // 2. The $I metadata parses and carries the real file size.
            var destinationName = Path.GetFileName(moved.TrashDestination);
            Assert.StartsWith("$R", destinationName, StringComparison.Ordinal);
            var metadataPath = Path.Combine(
                Path.GetDirectoryName(moved.TrashDestination)!,
                "$I" + destinationName["$R".Length..]);
            Assert.True(File.Exists(metadataPath), $"$I metadata must exist next to {destinationName}");
            var header = File.ReadAllBytes(metadataPath);
            Assert.True(header.Length >= 16, "the $I file must carry at least version + size");
            var version = BitConverter.ToInt64(header, 0);
            Assert.InRange(version, 1, 3);
            Assert.Equal(originalLength, BitConverter.ToInt64(header, 8));

            // 3. Undo restores origin, size and mtime.
            var undo = executor.Undo(run.Items);
            var restored = Assert.Single(undo.Items);
            Assert.Equal(CleanupItemStatus.Restored, restored.Status);
            Assert.True(File.Exists(origin), "undo must put the file back at the origin");
            Assert.Equal(originalLength, new FileInfo(origin).Length);
            Assert.True(
                Math.Abs((File.GetLastWriteTimeUtc(origin) - originalModified).TotalSeconds) <= 1,
                "restore must preserve the modification time");

            // 4. The log matches reality: one trash success, one restore success.
            var log = new ActionLog(logPath).Read();
            Assert.Equal(2, log.Count);
            var trashEntry = Assert.Single(log, e => e.Method == ActionLogEntry.TrashMethod);
            Assert.True(trashEntry.Success);
            Assert.Equal(origin, trashEntry.FullPath);
            Assert.Equal(originalLength, trashEntry.Bytes);
            Assert.Equal(moved.TrashDestination, trashEntry.TrashDestination);
            var restoreEntry = Assert.Single(log, e => e.Method == ActionLogEntry.RestoreMethod);
            Assert.True(restoreEntry.Success);
            Assert.Equal(origin, restoreEntry.FullPath);
        }
        finally
        {
            // Self-created temp dir only (AGENTS.md destructive-ops rule).
            try
            {
                Directory.Delete(workDir, recursive: true);
            }
            catch
            {
                // A leftover temp dir is worse than a crash here? No: never fail the run
                // on cleanup; the next run uses a fresh GUID.
            }
        }
    }
}
