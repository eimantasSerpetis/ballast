using Ballast.Core.Scanning;
using Ballast.WebApi;
using Ballast.WebApi.Tests;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Slice 23 cleanup queue service: add/dedupe (case-insensitive, no-op not error),
/// protected rejection with reason, missing-flag advisory on list, risk/source travel
/// at add time, remove/clear, and the queue.json persistence round trip.
/// </summary>
public sealed class QueueServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ballast-queue-{Guid.NewGuid():N}");
    private readonly FakeFs _fs = new();

    private QueueService NewService(IReadOnlyList<string>? protectedPaths = null) =>
        new(Path.Combine(_directory, "queue.json"), _fs, protectedPaths ?? []);

    private static Dtos.QueueItemDto Item(string path, bool isDirectory = false, long bytes = 100, string risk = "review", string source = "s1") =>
        new(path, isDirectory, bytes, risk, source);

    private static readonly IReadOnlyList<string> Protected = ["C:\\Windows"];

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    // --- add / dedupe ---

    [Fact]
    public void Add_AddsEntries_WithRiskAndSourceTravelling()
    {
        var service = NewService();
        var outcomes = service.Add([
            Item("C:\\data\\temp\\a.log", bytes: 500, risk: "safe", source: "scan-1"),
            Item("C:\\data\\big", isDirectory: true, bytes: 900, risk: "risky", source: "scan-2"),
        ]);

        var all = service.List();
        Assert.Equal(2, all.Count);
        Assert.Equal("C:\\data\\temp\\a.log", all.Entries[0].Path);
        Assert.Equal(500, all.Entries[0].Bytes);
        Assert.Equal("safe", all.Entries[0].Risk);
        Assert.Equal("scan-1", all.Entries[0].SourceScanId);
        Assert.Equal("risky", all.Entries[1].Risk);
        Assert.Equal("scan-2", all.Entries[1].SourceScanId);
        Assert.True(all.Entries[1].IsDirectory);
        Assert.All(outcomes, o => Assert.Equal("added", o.Outcome));
    }

    [Fact]
    public void Add_DedupesCaseInsensitively_NoOpNotError()
    {
        var service = NewService();
        var outcomes = service.Add([
            Item("C:\\data\\a.log"),
            Item("c:\\DATA\\A.LOG"),
        ]);

        Assert.Equal(1, service.List().Count);
        Assert.Equal("added", outcomes[0].Outcome);
        Assert.Equal("duplicate", outcomes[1].Outcome);
        Assert.Equal("already queued", outcomes[1].Reason);
    }

    [Fact]
    public void Add_EntriesFromTwoScans_BothStay()
    {
        var service = NewService();
        service.Add([Item("C:\\one\\a.log", source: "scan-1")]);
        service.Add([Item("C:\\two\\b.log", source: "scan-2")]);

        var all = service.List();
        Assert.Equal(2, all.Count);
        Assert.Contains(all.Entries, e => e.SourceScanId == "scan-1");
        Assert.Contains(all.Entries, e => e.SourceScanId == "scan-2");
    }

    [Fact]
    public void Add_UnknownRiskFallsBackToReview()
    {
        var service = NewService();
        service.Add([Item("C:\\data\\a.log", risk: "bogus")]);

        Assert.Equal("review", service.List().Entries[0].Risk);
    }

    [Fact]
    public void Add_NullOrEmptyPath_IsInvalid()
    {
        var service = NewService();
        var outcomes = service.Add([Item(""), null!]);

        Assert.Equal(0, service.List().Count);
        Assert.Equal("invalid", outcomes[0].Outcome);
        Assert.Equal("invalid", outcomes[1].Outcome);
    }

    // --- protected rejection ---

    [Fact]
    public void Add_ProtectedPathRejected_WithReason_NeverQueued()
    {
        // Protected = a protected root itself or an ancestor of one; plain descendants
        // are queueable (Core ProtectedPathCheck semantics — temp/cache rules need them).
        var service = NewService(Protected);
        var outcomes = service.Add([
            Item("C:\\Windows"),
            Item("C:\\Windows\\Temp\\cache"),
            Item("C:\\Users\\me\\Downloads\\old.log"),
        ]);

        Assert.Equal(2, service.List().Count);
        Assert.Equal("protected", outcomes[0].Outcome);
        Assert.Equal("protected system path — never queued", outcomes[0].Reason);
        Assert.Equal("added", outcomes[1].Outcome);
        Assert.Equal("added", outcomes[2].Outcome);
    }

    [Fact]
    public void Add_ProtectedRejected_EvenWhenAlreadyQueued_StillNotQueued()
    {
        var service = NewService(Protected);
        service.Add([Item("C:\\data\\a.log")]);
        service.Add([Item("C:\\Windows"), Item("c:\\data\\A.LOG")]);

        var all = service.List();
        Assert.Single(all.Entries);
        Assert.Equal("C:\\data\\a.log", all.Entries[0].Path);
    }

    // --- missing flag (advisory) ---

    [Fact]
    public void List_FlagsMissingPaths_EntryStays()
    {
        _fs.AddDirectory("C:\\data");
        _fs.AddFile("C:\\data\\a.log", 10);
        _fs.AddDirectory("C:\\data\\logs");
        var service = NewService();
        service.Add([Item("C:\\data\\a.log"), Item("C:\\data\\logs", isDirectory: true)]);

        Assert.All(service.List().Entries, e => Assert.False(e.Missing));

        // The file vanishes on disk, the folder remains.
        _fs.RemoveFile("C:\\data\\a.log");

        var all = service.List();
        Assert.Equal(2, all.Count);
        Assert.Single(all.Entries, e => e.Missing);
        Assert.Equal("C:\\data\\a.log", all.Entries.Single(e => e.Missing).Path);
    }

    // --- remove / clear ---

    [Fact]
    public void Remove_MatchesCaseInsensitively_ReturnsCount()
    {
        var service = NewService();
        service.Add([Item("C:\\data\\a.log"), Item("C:\\data\\b.log"), Item("C:\\data\\c.log")]);

        Assert.Equal(1, service.Remove(["C:\\DATA\\A.LOG"]));
        Assert.Equal(2, service.List().Count);

        Assert.Equal(0, service.Remove(["C:\\not\\queued"]));
        Assert.Equal(2, service.List().Count);
    }

    [Fact]
    public void Clear_EmptiesQueue_AndPersists()
    {
        var service = NewService();
        service.Add([Item("C:\\data\\a.log"), Item("C:\\data\\b.log")]);

        service.Clear();

        Assert.Equal(0, service.List().Count);
        // Reopen: the empty queue persisted.
        Assert.Equal(0, NewService().List().Count);
    }

    // --- persistence round trip ---

    [Fact]
    public void Queue_PersistsAcrossInstances()
    {
        var writer = NewService();
        writer.Add([
            Item("C:\\data\\a.log", bytes: 42, risk: "risky", source: "scan-9"),
            Item("C:\\data\\logs", isDirectory: true, bytes: 77, source: "scan-9"),
        ]);

        var reader = NewService();
        var all = reader.List();
        Assert.Equal(2, all.Count);
        Assert.Equal("C:\\data\\a.log", all.Entries[0].Path);
        Assert.Equal(42, all.Entries[0].Bytes);
        Assert.Equal("risky", all.Entries[0].Risk);
        Assert.Equal("scan-9", all.Entries[0].SourceScanId);
        Assert.True(all.Entries[1].IsDirectory);
        Assert.Equal("C:\\data\\logs", all.Entries[1].Path);
    }

    [Fact]
    public void Load_CorruptFile_DegradesToEmpty()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "queue.json"), "{ not json");
        var service = NewService();

        Assert.Equal(0, service.List().Count);
        service.Add([Item("C:\\data\\a.log")]);
        Assert.Equal(1, NewService().List().Count);
    }

    [Theory]
    [InlineData("[null]")]
    [InlineData("[{}]")]
    [InlineData("[{\"path\":\"\"}]")]
    [InlineData("[{\"path\":null}]")]
    [InlineData("{\"not\":\"an array\"}")]
    [InlineData("42")]
    [InlineData("null")]
    public void Load_CorruptOrPartialEntries_DegradesCleanly(string json)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "queue.json"), json);
        var service = NewService();

        var all = service.List();
        Assert.Equal(0, all.Count);

        // The queue remains usable: the next add overwrites the corrupt file cleanly.
        var outcomes = service.Add([Item("C:\\data\\a.log")]);
        Assert.Equal("added", Assert.Single(outcomes).Outcome);
        Assert.Equal(1, NewService().List().Count);
    }

    [Fact]
    public void Add_MixedValidAndBadEntries_KeepsOnlyValidRows()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(
            Path.Combine(_directory, "queue.json"),
            """[{"path":"C:\\data\\keep.log","isDirectory":false,"bytes":10,"risk":"safe","sourceScanId":"s","addedUtc":"2026-01-01T00:00:00Z"},null,{}]""");
        var service = NewService();

        var entries = service.List().Entries;
        var kept = Assert.Single(entries);
        Assert.Equal("C:\\data\\keep.log", kept.Path);
        Assert.Equal(10, kept.Bytes);
    }

    [Fact]
    public void Add_DedupesCaseVariantsAcrossCalls_KeepsFirstStoredPath()
    {
        var service = NewService();
        Assert.Equal("added", Assert.Single(service.Add([Item("C:\\Data\\Mixed.Case")])).Outcome);
        Assert.Equal("duplicate", Assert.Single(service.Add([Item("c:\\data\\mixed.case")])).Outcome);
        Assert.Equal("duplicate", Assert.Single(service.Add([Item("C:\\DATA\\MIXED.CASE")])).Outcome);

        var entry = Assert.Single(service.List().Entries);
        Assert.Equal("C:\\Data\\Mixed.Case", entry.Path);
    }

    [Fact]
    public void Add_ZeroItems_ReturnsNoOutcomes()
    {
        var service = NewService();
        Assert.Empty(service.Add([]));
        Assert.Empty(service.Add(null));
    }
}