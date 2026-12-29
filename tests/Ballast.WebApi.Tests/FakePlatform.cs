using Ballast.Core.Platform;

namespace Ballast.WebApi.Tests;

/// <summary>
/// Scriptable platform-services fake for the slice-24 cleanup-chain tests: trash moves,
/// restores, permanent deletes and quotas are recorded or delegated to injected handlers.
/// Same shape as the App.Tests fake — the queue-flow coverage ports 1:1.
/// </summary>
internal sealed class FakePlatformServices : IPlatformServices, IProtectedPathSource
{
    public IReadOnlyList<string> Protected { get; set; } = [];

    public Func<string, TrashQuota?>? QuotaForVolume { get; set; }

    /// <summary>Overrides the trash move result per path; default moves to a fake bin path.</summary>
    public Func<string, TrashMoveResultItem>? MoveHandler { get; set; }

    public Func<string, RestoreResult>? RestoreHandler { get; set; }

    public bool PermanentDeleteSucceeds { get; set; } = true;

    public List<string> TrashedPaths { get; } = [];

    public List<string> RestoreRequests { get; } = [];

    public List<string> PermanentDeletes { get; } = [];

    public List<string> RevealRequests { get; } = [];

    public bool RevealSucceeds { get; set; } = true;

    public IReadOnlyList<DriveModel> GetDrives() => [];

    public IReadOnlyList<QuickTarget> GetQuickTargets() => [];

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
        return RestoreHandler?.Invoke(trashDestination)
            ?? new RestoreResult(trashDestination, trashDestination.Replace("\\\\FAKE-BIN\\", "C:\\"), null);
    }

    public PermanentDeleteResult PermanentDelete(string path)
    {
        PermanentDeletes.Add(path);
        return new PermanentDeleteResult(path, PermanentDeleteSucceeds, PermanentDeleteSucceeds ? null : "fake delete failure");
    }

    public bool RevealInShell(string path)
    {
        RevealRequests.Add(path);
        return RevealSucceeds;
    }

    public IReadOnlyList<string> GetProtectedPaths() => Protected;

    public bool IsProtected(string path) => ProtectedPathCheck.IsProtected(path, Protected);
}
