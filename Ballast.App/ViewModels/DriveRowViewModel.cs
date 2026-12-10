using Ballast.Core.Formatting;
using Ballast.Core.Platform;

namespace Ballast.App.ViewModels;

/// <summary>One drive row on the target screen: "C:\ System", "412 GB / 931 GB", usage bar fraction.</summary>
public sealed class DriveRowViewModel(string rootPath, string volumeLabel, long usedBytes, long totalBytes) : ViewModelBase
{
    public string RootPath { get; } = rootPath;
    public string VolumeLabel { get; } = volumeLabel;
    public long UsedBytes { get; } = usedBytes;
    public long TotalBytes { get; } = totalBytes;

    public string Title => VolumeLabel.Length == 0 ? RootPath : $"{RootPath} {VolumeLabel}";

    public string UsageText => $"{DisplayFormat.FormatSize(UsedBytes)} / {DisplayFormat.FormatSize(TotalBytes)}";

    /// <summary>0..1 fill for the usage bar; 0 when capacity is unknown.</summary>
    public double UsedFraction => TotalBytes > 0 ? (double)UsedBytes / TotalBytes : 0;

    public static DriveRowViewModel From(DriveModel drive) => new(
        drive.RootPath,
        drive.VolumeLabel,
        drive.UsedBytes,
        drive.TotalBytes);
}
