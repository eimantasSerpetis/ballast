using Ballast.WebApi;

namespace Ballast.WebApi.Tests;

/// <summary>Scan-history persistence (decision 58): round trip, newest-first order, 100-entry cap, corrupt-file tolerance.</summary>
public sealed class HistoryStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ballast-history-{Guid.NewGuid():N}");

    private HistoryStore NewStore() => new(Path.Combine(_directory, "history.json"));

    private static HistoryEntry Entry(string path, string status = "completed", long files = 1) =>
        new(path, DateTimeOffset.UtcNow, 1234, status, files, 2, 3456);

    [Fact]
    public void Append_PersistsAcrossInstances_NewestFirst()
    {
        var writer = NewStore();
        writer.Append(Entry("C:\\first"));
        writer.Append(Entry("C:\\second", status: "cancelled"));

        var reader = NewStore();
        var entries = reader.Load();

        Assert.Equal(2, entries.Count);
        Assert.Equal("C:\\second", entries[0].Path);
        Assert.Equal("C:\\first", entries[1].Path);
        Assert.Equal("cancelled", entries[0].Status);
        Assert.Equal(1234, entries[0].DurationMs);
        Assert.Equal(1, entries[0].Files);
        Assert.Equal(2, entries[0].Folders);
        Assert.Equal(3456, entries[0].Bytes);
    }

    [Fact]
    public void Append_CapsAt100Entries()
    {
        var store = NewStore();
        for (var i = 0; i < 105; i++)
        {
            store.Append(Entry($"C:\\scan-{i:000}"));
        }

        var entries = store.Load();
        Assert.Equal(HistoryStore.MaxEntries, entries.Count);
        Assert.Equal("C:\\scan-104", entries[0].Path); // newest kept
        Assert.Equal("C:\\scan-005", entries[^1].Path); // oldest kept
    }

    [Fact]
    public void Missing_OrCorruptFile_LoadsEmpty_AndAppendRecovers()
    {
        Assert.Empty(NewStore().Load());

        var corrupt = NewStore();
        Directory.CreateDirectory(_directory);
        File.WriteAllText(corrupt.FilePath, "{ not json");
        Assert.Empty(corrupt.Load());

        corrupt.Append(Entry("C:\\after-corrupt"));
        Assert.Equal(["C:\\after-corrupt"], corrupt.Load().Select(e => e.Path).ToList());
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // best-effort cleanup of a self-created temp dir
        }
    }
}
