using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using Ballast.Core.Platform;

namespace Ballast.Platform;

/// <summary>
/// Real-OS <see cref="IPlatformServices"/>. Drive enumeration includes fixed and removable
/// drives with ready media (decision 5: external drives in MVP, network drives out);
/// unreadable/offline entries are skipped, never thrown. Also serves the protected-path
/// denylist (PROJECT_BRIEF §6) and the Windows trash layer (slice 08): every trash call
/// runs on a dedicated STA thread, is never silent about permanent deletion, and reports
/// per-item results.
/// </summary>
public sealed class PlatformServices : IPlatformServices, IProtectedPathSource
{
    public static PlatformServices Instance { get; } = new();

    public IReadOnlyList<string> GetProtectedPaths() => ProtectedPaths.GetForCurrentOs();

    public bool IsProtected(string path) =>
        ProtectedPathCheck.IsProtected(path, GetProtectedPaths());

    public IReadOnlyList<DriveModel> GetDrives()
    {
        var drives = new List<DriveModel>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                var type = drive.DriveType;
                if (type is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady)
                {
                    continue;
                }

                try
                {
                    drives.Add(new DriveModel(
                        RootPath: drive.Name,
                        VolumeLabel: SafeLabel(drive),
                        TotalBytes: drive.TotalSize,
                        FreeBytes: drive.AvailableFreeSpace));
                }
                catch
                {
                    // Drive vanished or refuses metadata between IsReady and the reads; skip it.
                }
            }
        }
        catch
        {
            // Drive enumeration itself failed; return whatever was collected (possibly none).
        }

        return drives;
    }

    public bool SupportsTrash => OperatingSystem.IsWindows();

    public IReadOnlyList<QuickTarget> GetQuickTargets()
    {
        var targets = new List<QuickTarget>();
        try
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            // Downloads has no simple SpecialFolder mapping; the default location under the
            // profile covers standard setups. The exist-check keeps non-default setups clean.
            var downloads = Path.Combine(profile, "Downloads");
            if (profile.Length > 0 && Directory.Exists(downloads))
            {
                targets.Add(new QuickTarget("Downloads", downloads));
            }

            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (Directory.Exists(documents))
            {
                targets.Add(new QuickTarget("Documents", documents));
            }

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (Directory.Exists(desktop))
            {
                targets.Add(new QuickTarget("Desktop", desktop));
            }

            if (profile.Length > 0 && Directory.Exists(profile))
            {
                targets.Add(new QuickTarget("Profile", profile));
            }
        }
        catch
        {
            // Known-folder resolution failed; return whatever was collected (possibly none).
        }

        return targets;
    }

    public TrashQuota? GetTrashQuota(string volumeRoot)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        return GetTrashQuotaWindows(volumeRoot);
    }

    public IReadOnlyList<TrashMoveResultItem> MoveToTrash(IReadOnlyList<string> paths)
    {
        if (!OperatingSystem.IsWindows())
        {
            return [.. paths.Select(p => TrashMoveResultItem.Fail(p, "This platform has no trash layer."))];
        }

        return MoveToTrashWindows(paths);
    }

    public RestoreResult RestoreFromTrash(string trashDestination)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new RestoreResult(trashDestination, null, "This platform has no trash layer.");
        }

        return RestoreFromTrashWindows(trashDestination);
    }

    public PermanentDeleteResult PermanentDelete(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new PermanentDeleteResult(path, false, "This platform has no delete layer.");
        }

        return PermanentDeleteWindows(path);
    }

    /// <summary>
    /// Slice 32 (decision 76): Windows uses explorer.exe with "/select,&lt;path&gt;" for files and
    /// the folder path for folders, passed through ProcessStartInfo.ArgumentList (one argument,
    /// never a shell string). Linux opens the parent folder with xdg-open, macOS selects with
    /// "open -R". Never throws; any failure returns false.
    /// </summary>
    public bool RevealInShell(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            {
                return false;
            }

            var full = Path.GetFullPath(path);
            var isDirectory = Directory.Exists(full);
            var isFile = !isDirectory && File.Exists(full);
            if (!isDirectory && !isFile)
            {
                // Missing path or an unresolvable reparse-point target.
                return false;
            }

            ProcessStartInfo start;
            if (OperatingSystem.IsWindows())
            {
                start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                start.ArgumentList.Add(isFile ? "/select," + full : full);
            }
            else if (OperatingSystem.IsMacOS())
            {
                start = new ProcessStartInfo("open") { UseShellExecute = false };
                start.ArgumentList.Add("-R");
                start.ArgumentList.Add(full);
            }
            else
            {
                var folder = isDirectory ? full : Path.GetDirectoryName(full);
                if (string.IsNullOrEmpty(folder))
                {
                    return false;
                }

                start = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
                start.ArgumentList.Add(folder);
            }

            using var process = Process.Start(start);
            return process is not null;
        }
        catch
        {
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    private static TrashQuota? GetTrashQuotaWindows(string volumeRoot)
    {
        try
        {
            var root = volumeRoot.TrimEnd('\\', '/') + '\\';
            return TrashInterop.GetTrashQuota(root) is { } quota
                ? new TrashQuota(root, quota.CapacityBytes, quota.UsedBytes)
                : null;
        }
        catch
        {
            return null; // Quota unknown → callers keep the volume in the normal trash section.
        }
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<TrashMoveResultItem> MoveToTrashWindows(IReadOnlyList<string> paths)
    {
        IReadOnlyList<TrashInterop.BatchItemResult> results = [];
        StaRunner.Run(() => results = TrashInterop.MoveToTrash(paths));
        return [.. results.Select(r => new TrashMoveResultItem(r.SourcePath, r.Moved, r.Destination, r.Error))];
    }

    [SupportedOSPlatform("windows")]
    private static RestoreResult RestoreFromTrashWindows(string trashDestination)
    {
        string? restoredPath = null;
        string? error = null;
        try
        {
            StaRunner.Run(() =>
            {
                (restoredPath, error) = RestoreOnWindows(trashDestination);
            });
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }

        return new RestoreResult(trashDestination, restoredPath, error);
    }

    [SupportedOSPlatform("windows")]
    private static (string?, string?) RestoreOnWindows(string trashDestination) =>
        RecycleBinFile.Restore(
            trashDestination,
            isProtected: path => ProtectedPathCheck.IsProtected(path, ProtectedPaths.GetForCurrentOs()),
            pathExists: path => File.Exists(path) || Directory.Exists(path),
            deleteMetadata: metadataPath =>
            {
                try
                {
                    File.Delete(metadataPath);
                }
                catch
                {
                    // A leftover $I file is harmless; the shell cleans it up on its own schedule.
                }
            });

    [SupportedOSPlatform("windows")]
    private static PermanentDeleteResult PermanentDeleteWindows(string path)
    {
        try
        {
            string? error = null;
            bool deleted = true;
            StaRunner.Run(() => (deleted, error) = TrashInterop.PermanentDelete(path));
            return new PermanentDeleteResult(path, deleted, error ?? (deleted ? null : "Deletion failed."));
        }
        catch (Exception ex)
        {
            return new PermanentDeleteResult(path, false, ex.Message);
        }
    }

    private static string SafeLabel(DriveInfo drive)
    {
        try
        {
            return drive.VolumeLabel;
        }
        catch
        {
            return string.Empty;
        }
    }
}
