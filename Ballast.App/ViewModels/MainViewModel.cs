using System.Collections.ObjectModel;
using System.Globalization;
using Ballast.Core.Formatting;

namespace Ballast.App.ViewModels;

/// <summary>
/// Screen 3 skeleton: header with a breadcrumb placeholder, drive sidebar, and the five tabs
/// as empty placeholders — their content lands in slices 05–09.
/// </summary>
public sealed class MainViewModel(ScanSummary summary, IReadOnlyList<DriveRowViewModel> drives) : ViewModelBase
{
    public string ScannedRoot { get; } = summary.RootPath;

    public string BreadcrumbText { get; } = summary.RootPath;

    /// <summary>Subtle persisted badge when the scan skipped entries (access errors).</summary>
    public string SkippedText { get; } =
        summary.Skipped == 0
            ? string.Empty
            : $"{summary.Skipped.ToString(CultureInfo.InvariantCulture)} items skipped (no access)";

    public bool HasSkipped => SkippedText.Length > 0;

    public string StatsText { get; } = summary.StatsText;

    public ObservableCollection<DriveRowViewModel> Drives { get; } = [.. drives];

    public string SelectedTab { get; set; } = "Tree";
}

/// <summary>Immutable totals of a finished (or cancelled) scan, for display.</summary>
public sealed record ScanSummary(string RootPath, long Files, long Directories, long TotalBytes, long Skipped)
{
    public string StatsText =>
        $"{Files.ToString(CultureInfo.InvariantCulture)} files, {Directories.ToString(CultureInfo.InvariantCulture)} directories, "
        + $"{DisplayFormat.FormatSize(TotalBytes)}";
}
