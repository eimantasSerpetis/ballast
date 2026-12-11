using System.Collections.ObjectModel;
using System.Globalization;
using Ballast.Core.Formatting;
using Ballast.Core.Scanning;

namespace Ballast.App.ViewModels;

/// <summary>
/// Screen 3: header with breadcrumb + re-scan, drive sidebar, skipped-items badge with
/// expandable details, and the five tabs. Tab content lands in slices 05–09; the Tree
/// tab exists from slice 05 on, the others stay placeholders.
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private bool _isSkippedDetailsVisible;

    public MainViewModel(
        ScanSummary summary,
        IReadOnlyList<DriveRowViewModel> drives,
        SizeNode? treeRoot = null,
        IReadOnlyList<ScanError>? skippedDetails = null,
        Action? reScan = null)
    {
        ScannedRoot = summary.RootPath;
        BreadcrumbText = summary.RootPath;
        SkippedText =
            summary.Skipped == 0
                ? string.Empty
                : $"{summary.Skipped.ToString(CultureInfo.InvariantCulture)} items skipped (no access)";
        StatsText = summary.StatsText;
        Drives = [.. drives];
        Tree = treeRoot is null ? null : new TreeTabViewModel(treeRoot);
        Largest = treeRoot is null ? null : new LargestTabViewModel(treeRoot, LocateInTree);
        Suggestions = treeRoot is null ? null : new SuggestionsTabViewModel(treeRoot);
        if (Largest is not null)
        {
            // Tree-tab filter indicator tracks the Largest tab's applied chips.
            Largest.PropertyChanged += (_, _) => RefreshTreeFilterIndicator();
        }

        RefreshTreeFilterIndicator();
        ReScanCommand = reScan is null ? null : new RelayCommand(reScan);
        ToggleSkippedDetailsCommand = new RelayCommand(
            () => IsSkippedDetailsVisible = !IsSkippedDetailsVisible);
        SkippedDetails =
        [
            .. (skippedDetails ?? []).Select(e => $"{e.Path} — {e.Kind}"),
        ];
    }

    public string ScannedRoot { get; }

    /// <summary>Fallback breadcrumb (root path) when no tab drives navigation yet.</summary>
    public string BreadcrumbText { get; }

    /// <summary>Subtle persisted badge when the scan skipped entries (access errors).</summary>
    public string SkippedText { get; }

    public bool HasSkipped => SkippedText.Length > 0;

    public string StatsText { get; }

    /// <summary>One line per skipped entry, e.g. "C:\System — AccessDenied".</summary>
    public IReadOnlyList<string> SkippedDetails { get; }

    public bool IsSkippedDetailsVisible
    {
        get => _isSkippedDetailsVisible;
        set => SetProperty(ref _isSkippedDetailsVisible, value);
    }

    public RelayCommand ToggleSkippedDetailsCommand { get; }

    /// <summary>Re-runs the scan of the same root; null when the shell didn't wire it.</summary>
    public RelayCommand? ReScanCommand { get; }

    public ObservableCollection<DriveRowViewModel> Drives { get; }

    /// <summary>Tree tab content; null only when a scan produced no tree at all.</summary>
    public TreeTabViewModel? Tree { get; }

    public bool HasTree => Tree is not null;

    /// <summary>Largest tab content (top files/folders + filters); null without a tree.</summary>
    public LargestTabViewModel? Largest { get; }

    public bool HasLargest => Largest is not null;

    /// <summary>Suggestions tab content (rule groups + selection); null without a tree.</summary>
    public SuggestionsTabViewModel? Suggestions { get; }

    public bool HasSuggestions => Suggestions is not null;

    /// <summary>Read-only filter indicator for the Tree tab, e.g. "Filters applied: ext=mp4".</summary>
    public string TreeFilterIndicatorText { get; private set; } = "";

    public bool HasTreeFilters => TreeFilterIndicatorText.Length > 0;

    private int _selectedTabIndex;

    /// <summary>Index of the active tab in the main window's TabControl (0 = Tree).</summary>
    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set => SetProperty(ref _selectedTabIndex, value);
    }

    /// <summary>Click-to-locate from the Largest tab: switch to Tree and drill to the row.</summary>
    private void LocateInTree(SizeNode node)
    {
        if (Tree is null)
        {
            return;
        }

        var folder = node.IsDirectory ? node : node.Parent ?? node;
        if (folder.IsDirectory)
        {
            Tree.NavigateInto(folder);
        }

        SelectedTabIndex = 0;
    }

    private void RefreshTreeFilterIndicator()
    {
        var description = Largest is null ? "" : Largest.AppliedDescription;
        TreeFilterIndicatorText =
            description.Length == 0 ? "" : $"Filters applied (read-only view): {description}";
        RaisePropertyChanged(nameof(TreeFilterIndicatorText));
        RaisePropertyChanged(nameof(HasTreeFilters));
    }
}

/// <summary>Immutable totals of a finished (or cancelled) scan, for display.</summary>
public sealed record ScanSummary(string RootPath, long Files, long Directories, long TotalBytes, long Skipped)
{
    public string StatsText =>
        $"{Files.ToString(CultureInfo.InvariantCulture)} files, {Directories.ToString(CultureInfo.InvariantCulture)} directories, "
        + $"{DisplayFormat.FormatSize(TotalBytes)}";
}
