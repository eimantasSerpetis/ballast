using Ballast.Core.Formatting;
using Ballast.Core.Platform;

namespace Ballast.App.ViewModels;

/// <summary>Usage-bar color category (decision 48): green under 70%, amber 70–90%, red at 90%+.</summary>
public enum DriveUsageLevel
{
    Ok,
    Warn,
    Full,
}

/// <summary>One drive row on the target screen: "C:\ System", "412 GB / 931 GB", usage bar fraction.</summary>
public sealed class DriveRowViewModel(string rootPath, string volumeLabel, long usedBytes, long totalBytes) : ViewModelBase
{
    private long _usedBytes = usedBytes;
    private long _totalBytes = totalBytes;

    public string RootPath { get; } = rootPath;

    public string VolumeLabel { get; } = volumeLabel;

    public long UsedBytes => _usedBytes;

    public long TotalBytes => _totalBytes;

    public string Title => VolumeLabel.Length == 0 ? RootPath : $"{RootPath} {VolumeLabel}";

    /// <summary>Short label for the slim sidebar strip (drive root without separator).</summary>
    public string ShortLabel => RootPath.TrimEnd('\\', '/');

    public string UsageText => $"{DisplayFormat.FormatSize(_usedBytes)} / {DisplayFormat.FormatSize(_totalBytes)}";

    /// <summary>0..1 fill for the usage bar; 0 when capacity is unknown.</summary>
    public double UsedFraction => _totalBytes > 0 ? (double)_usedBytes / _totalBytes : 0;

    /// <summary>Threshold category for the usage bar: Ok &lt;70%, Warn 70–90%, Full ≥90%.</summary>
    public DriveUsageLevel UsageLevel =>
        UsedFraction < 0.7 ? DriveUsageLevel.Ok :
        UsedFraction < 0.9 ? DriveUsageLevel.Warn :
        DriveUsageLevel.Full;

    /// <summary>Bool projections for XAML class bindings (no brushes in VMs, decision 48).</summary>
    public bool IsUsageOk => UsageLevel == DriveUsageLevel.Ok;

    public bool IsUsageWarn => UsageLevel == DriveUsageLevel.Warn;

    public bool IsUsageFull => UsageLevel == DriveUsageLevel.Full;

    /// <summary>
    /// Refreshes the usage numbers in place (drive list refresh after a scan completes);
    /// raises change notifications so bound bars and texts update.
    /// </summary>
    internal void UpdateUsage(long usedBytes, long totalBytes)
    {
        if (_usedBytes == usedBytes && _totalBytes == totalBytes)
        {
            return;
        }

        _usedBytes = usedBytes;
        _totalBytes = totalBytes;
        RaisePropertyChanged(nameof(UsedBytes));
        RaisePropertyChanged(nameof(TotalBytes));
        RaisePropertyChanged(nameof(UsageText));
        RaisePropertyChanged(nameof(UsedFraction));
        RaisePropertyChanged(nameof(UsageLevel));
        RaisePropertyChanged(nameof(IsUsageOk));
        RaisePropertyChanged(nameof(IsUsageWarn));
        RaisePropertyChanged(nameof(IsUsageFull));
    }

    public static DriveRowViewModel From(DriveModel drive) => new(
        drive.RootPath,
        drive.VolumeLabel,
        drive.UsedBytes,
        drive.TotalBytes);
}
