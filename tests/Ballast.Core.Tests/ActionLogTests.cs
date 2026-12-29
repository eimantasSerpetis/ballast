using System.Text.Json;
using Ballast.Core.Cleanup;
using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Xunit;

namespace Ballast.Core.Tests;

/// <summary>Action log JSONL: round-trip, corrupt-line tolerance, restorability gate.</summary>
public sealed class ActionLogTests : IDisposable
{
    private readonly string _path;

    public ActionLogTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"ballast-log-{Guid.NewGuid():N}", "actions.jsonl");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_path)!, recursive: true);
        }
        catch
        {
            // best-effort cleanup of our own temp dir
        }
    }

    [Fact]
    public void Append_Then_Read_RoundTrips()
    {
        var log = new ActionLog(_path);
        var timestamp = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
        log.Append(new ActionLogEntry(
            timestamp, @"C:\tmp\a.txt", false, 12, timestamp,
            ActionLogEntry.TrashMethod, @"C:\$Recycle.Bin\S-1-5-18\$R1A2B.txt", true, null));
        log.Append(new ActionLogEntry(
            timestamp, @"C:\tmp\b.iso", false, 99999, timestamp,
            ActionLogEntry.PermanentMethod, null, true, null));

        var read = new ActionLog(_path).Read();
        Assert.Equal(2, read.Count);
        Assert.Equal(ActionLogEntry.TrashMethod, read[0].Method);
        Assert.Equal(@"C:\tmp\a.txt", read[0].FullPath);
        Assert.Equal(@"C:\$Recycle.Bin\S-1-5-18\$R1A2B.txt", read[0].TrashDestination);
        Assert.True(read[0].IsRestorable);
        Assert.False(read[1].IsRestorable); // permanent is never restorable
    }

    [Fact]
    public void Corrupt_Lines_Are_Skipped()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var timestamp = DateTimeOffset.UtcNow;
        File.WriteAllText(
            _path,
            "[not valid json\n" +
            "garbage{{{ \n" +
            JsonSerializerMessage(timestamp) + "\n");
        var read = new ActionLog(_path).Read();
        Assert.Single(read);
    }

    private static string JsonSerializerMessage(DateTimeOffset timestamp) =>
        System.Text.Json.JsonSerializer.Serialize(new ActionLogEntry(
            timestamp, @"C:\x", false, 1, timestamp, ActionLogEntry.TrashMethod, null, false, "no"));

    [Fact]
    public void JsonNull_And_EmptyLines_Are_Skipped()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var timestamp = DateTimeOffset.UtcNow;
        File.WriteAllText(
            _path,
            "null\n" +
            "\n" +
            JsonSerializerMessage(timestamp) + "\n" +
            "null\n");
        var read = new ActionLog(_path).Read();
        Assert.Single(read);
        Assert.Equal(@"C:\x", read[0].FullPath);
    }

    [Fact]
    public void Missing_File_Reads_Empty()
    {
        Assert.Empty(new ActionLog(_path).Read());
    }

    [Fact]
    public void Failed_Entries_Are_Never_Restorable()
    {
        var timestamp = DateTimeOffset.UtcNow;
        var entry = new ActionLogEntry(
            timestamp, @"C:\x", false, 1, timestamp, ActionLogEntry.TrashMethod, @"C:\$Recycle.Bin\$R9.txt", false, "locked");
        Assert.False(entry.IsRestorable);
    }
}

/// <summary>CleanupExecutor: the safety chain on a fake platform.</summary>
public sealed class CleanupExecutorTests
{
    private static CleanupEntry File(string path, long bytes = 10) =>
        new(path, false, bytes, "r", "Rule", SuggestionRisk.Safe);

    private static string TempLogPath()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"ballast-exec-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "actions.jsonl");
    }

    private sealed class FakePlatform : IPlatformServices, IProtectedPathSource
    {
        public List<string> Protected { get; set; } = [];
        public List<string> Trashed { get; } = [];
        public Dictionary<string, string> Destinations { get; } = [];
        public List<string> FailedPaths { get; set; } = [];
        public Func<string, RestoreResult>? RestoreHandler { get; set; }
        public List<string> RestoreRequests { get; } = [];
        public List<string> PermanentDeletes { get; } = [];

        public IReadOnlyList<DriveModel> GetDrives() => [];

        public IReadOnlyList<QuickTarget> GetQuickTargets() => [];

        public bool SupportsTrash => true;

        public TrashQuota? GetTrashQuota(string volumeRoot) => null;

        public IReadOnlyList<TrashMoveResultItem> MoveToTrash(IReadOnlyList<string> paths)
        {
            var results = new List<TrashMoveResultItem>();
            foreach (var path in paths)
            {
                Trashed.Add(path);
                if (FailedPaths.Contains(path))
                {
                    results.Add(TrashMoveResultItem.Fail(path, "fake: locked"));
                }
                else
                {
                    Destinations.TryGetValue(path, out var destination);
                    results.Add(TrashMoveResultItem.Ok(path, destination ?? @"C:\$Recycle.Bin\fake\$R" + path.GetHashCode()));
                }
            }

            return results;
        }

        public RestoreResult RestoreFromTrash(string trashDestination)
        {
            RestoreRequests.Add(trashDestination);
            return RestoreHandler?.Invoke(trashDestination)
                ?? new RestoreResult(trashDestination, @"C:\restored.txt", null);
        }

        public PermanentDeleteResult PermanentDelete(string path)
        {
            PermanentDeletes.Add(path);
            return new PermanentDeleteResult(path, true, null);
        }

        public bool RevealInShell(string path) => false;

        public IReadOnlyList<string> GetProtectedPaths() => Protected;

        public bool IsProtected(string path) => Protected.Contains(path);
    }

    [Fact]
    public void Protected_Path_ReCheck_Blocks_A_Path_Injected_After_Review()
    {
        var platform = new FakePlatform { Protected = [@"C:\Users"] };
        var logPath = TempLogPath();
        var executor = new CleanupExecutor(platform, platform, new ActionLog(logPath));

        var entries = new[] { File(@"C:\Users"), File(@"C:\tmp\ok.txt") };
        var run = executor.DeleteToTrash(entries);

        var blocked = Assert.Single(run.Items, i => i.Status == CleanupItemStatus.BlockedProtected);
        Assert.Equal(@"C:\Users", blocked.Entry.FullPath);
        Assert.Equal(CleanupItemStatus.DeletedToTrash, run.Items[1].Status);
        // Blocked attempts produce a log entry too.
        var log = new ActionLog(logPath).Read();
        Assert.Equal(2, log.Count);
        Assert.Contains(log, e => !e.Success && e.Error == "Protected path.");
    }

    [Fact]
    public void Every_Deletion_Attempt_Produces_A_Log_Entry()
    {
        var platform = new FakePlatform { FailedPaths = [@"C:\locked.txt"] };
        var logPath = TempLogPath();
        var executor = new CleanupExecutor(platform, platform, new ActionLog(logPath));

        var run = executor.DeleteToTrash([
            File(@"C:\locked.txt"),
            File(@"C:\fine.txt", 5),
        ]);

        var log = new ActionLog(logPath).Read();
        Assert.Equal(2, log.Count);
        Assert.Contains(log, e => e.FullPath == @"C:\locked.txt" && !e.Success);
        Assert.Contains(log, e => e.FullPath == @"C:\fine.txt" && e.Success && e.TrashDestination is not null);
        Assert.Equal(1, run.FreedBytes / 5);
    }

    [Fact]
    public void Permanent_Deletion_Requires_The_Explicit_Confirm()
    {
        var platform = new FakePlatform();
        var logPath = TempLogPath();
        var executor = new CleanupExecutor(platform, platform, new ActionLog(logPath));
        var entry = File(@"C:\tmp\x.iso");

        var unconfirmed = executor.DeletePermanently([entry], confirmed: false);
        Assert.DoesNotContain(entry.FullPath, platform.PermanentDeletes);
        Assert.All(unconfirmed.Items, i => Assert.Equal(CleanupItemStatus.Failed, i.Status));

        var confirmed = executor.DeletePermanently([entry], confirmed: true);
        Assert.Equal(CleanupItemStatus.DeletedPermanently, confirmed.Items[0].Status);
        Assert.Single(platform.PermanentDeletes);
        var log = new ActionLog(logPath).Read();
        Assert.Equal(2, log.Count); // unconfirmed attempt + confirmed deletion, both logged
        Assert.Contains(log, e => e.Method == ActionLogEntry.PermanentMethod && e.IsRestorable == false);
    }

    [Fact]
    public void Undo_Restores_Every_Trashed_Entry_And_Reports_Per_Item()
    {
        var platform = new FakePlatform
        {
            FailedPaths = [@"C:\locked.txt"],
        };
        platform.Destinations[@"C:\fine.txt"] = @"C:\$Recycle.Bin\fake\$Ra.txt";
        var logPath = TempLogPath();
        var executor = new CleanupExecutor(platform, platform, new ActionLog(logPath));

        var run = executor.DeleteToTrash([
            File(@"C:\locked.txt"),
            File(@"C:\fine.txt", 7),
        ]);

        var undo = executor.Undo(run.Items);
        // The locked entry failed, so undo only touches the fine one.
        var restore = Assert.Single(undo.Items);
        Assert.Equal(CleanupItemStatus.Restored, restore.Status);
        Assert.Equal(@"C:\fine.txt", restore.Entry.FullPath);
        Assert.Single(platform.RestoreRequests);
        Assert.Equal(@"C:\$Recycle.Bin\fake\$Ra.txt", platform.RestoreRequests[0]);
        var log = new ActionLog(logPath).Read();
        Assert.Contains(log, e => e.Method == ActionLogEntry.RestoreMethod && e.Success);
    }

    [Fact]
    public void Undo_Failure_Reports_Per_Item_Reason()
    {
        var platform = new FakePlatform
        {
            RestoreHandler = _ => new RestoreResult(@"C:\$Recycle.Bin\fake\$Ra.txt", null, "original path is occupied"),
        };
        var logPath = TempLogPath();
        var executor = new CleanupExecutor(platform, platform, new ActionLog(logPath));
        var run = executor.DeleteToTrash([File(@"C:\fine.txt")]);

        var undo = executor.Undo(run.Items);
        var item = Assert.Single(undo.Items);
        Assert.Equal(CleanupItemStatus.Failed, item.Status);
        Assert.Contains("occupied", item.Error);
    }

    [Fact]
    public void Cancelled_Token_Fails_The_Remaining_Items()
    {
        var platform = new FakePlatform();
        var logPath = TempLogPath();
        var executor = new CleanupExecutor(platform, platform, new ActionLog(logPath));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var run = executor.DeleteToTrash([File(@"C:\a.txt"), File(@"C:\b.txt")], cancellationToken: cts.Token);
        Assert.All(run.Items, i => Assert.Equal(CleanupItemStatus.Failed, i.Status));
        Assert.Empty(platform.Trashed);
    }

    [Fact]
    public void Progress_Receives_Every_Result()
    {
        var platform = new FakePlatform();
        var logPath = TempLogPath();
        var executor = new CleanupExecutor(platform, platform, new ActionLog(logPath));
        var reported = new List<CleanupItemResult>();
        var progress = new SynchronousProgress(reported.Add);

        executor.DeleteToTrash([File(@"C:\a.txt"), File(@"C:\b.txt")], progress);
        Assert.Equal(2, reported.Count);
    }

    [Fact]
    public void RestorableItems_Excludes_Failures_And_Permanent()
    {
        var platform = new FakePlatform { FailedPaths = [@"C:\locked.txt"] };
        var logPath = TempLogPath();
        var executor = new CleanupExecutor(platform, platform, new ActionLog(logPath));
        var run = executor.DeleteToTrash([File(@"C:\locked.txt"), File(@"C:\fine.txt")]);
        Assert.Single(CleanupExecutor.RestorableItems(run));
    }

    private sealed class SynchronousProgress(Action<CleanupItemResult> report) : IProgress<CleanupItemResult>
    {
        public void Report(CleanupItemResult value) => report(value);
    }
}
