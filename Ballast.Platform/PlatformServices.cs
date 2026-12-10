using System.IO;
using Ballast.Core.Platform;

namespace Ballast.Platform;

/// <summary>
/// Real-OS <see cref="IPlatformServices"/>. Drive enumeration includes fixed and removable
/// drives with ready media (decision 5: external drives in MVP, network drives out);
/// unreadable/offline entries are skipped, never thrown.
/// </summary>
public sealed class PlatformServices : IPlatformServices
{
    public static PlatformServices Instance { get; } = new();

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
