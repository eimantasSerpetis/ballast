using System.Collections.ObjectModel;
using System.Globalization;
using Ballast.Core.Cleanup;
using Ballast.Core.Formatting;
using Ballast.Core.Platform;
using Ballast.Core.Scanning;
using Ballast.Platform;

namespace Ballast.App.ViewModels;

/// <summary>
/// Screen 3: header with breadcrumb + re-scan, drive sidebar, skipped-items badge with
/// expandable details, and the five tabs. Tab content landed in slices 05–08 (Tree,
/// Largest, Suggestions, Queue); the Treemap tab stays a placeholder until slice 09.
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private bool _isSkippedDetailsVisible;

    public MainViewModel(
        ScanSummary summary,
        IReadOnlyList<DriveRowViewModel> drives,
        SizeNode? treeRoot = null,
        IReadOnlyList<ScanError>? skippedDetails = null,
        Action? reScan = null,
        IPlatformServices? platformServices = null,
        IProtectedPathSource? protectedPaths = null,
        IUiDispatcher? dispatcher = null,
        string? actionLogPath = null,
        Action<string>? openLog = null)
    {
        platformServices ??= PlatformServices.Instance;
        protectedPaths ??= PlatformServices.Instance;
        dispatcher ??= new AvaloniaUiDispatcher();
        actionLogPath ??= BallastPaths.ActionLogPath;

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
        Queue = treeRoot is null
            ? null
            : new QueueTabViewModel(platformServices, protectedPaths, dispatcher, actionLogPath, openLog);
        Treemap = treeRoot is null ? null : new TreemapTabViewModel(treeRoot);
        if (Tree is not null && Treemap is not null)
        {
            // Shared navigation (decision 43): the header breadcrumb stays Tree-driven, and the
            // treemap follows it — zooming the treemap drives the Tree tab, and any Tree-tab
            // navigation (drill-down, Largest locate, breadcrumb clicks) repoints the treemap.
            Treemap.ZoomRequested += node => Tree.NavigateInto(node);
            Tree.Breadcrumb.CollectionChanged += (_, _) => Treemap.SetFolder(Tree.CurrentFolder);
        }
        if (Largest is not null)
        {
            // Tree-tab filter indicator tracks the Largest tab's applied chips.
            Largest.PropertyChanged += (_, _) => RefreshTreeFilterIndicator();
        }

        if (Suggestions is not null && Queue is not null)
        {
            Suggestions.AddToQueueRequested += additions =>
            {
                Queue.AddEntries(additions.Select(a => new CleanupEntry(
                    FullPath: a.Item.FullPath,
                    IsDirectory: a.Item.IsDirectory,
                    Bytes: a.Item.Bytes,
                    RuleId: a.Rule.Id,
                    RuleDescription: a.Rule.Description,
                    Risk: a.Rule.Risk,
                    ModifiedUtc: a.Item.Evidence.Count > 0 ? a.Item.Evidence.Max(e => e.ModifiedUtc) : default)));
                SelectedTabIndex = QueueTabIndex;
            };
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

    /// <summary>Treemap tab content (shares navigation with the Tree tab); null without a tree.</summary>
    public TreemapTabViewModel? Treemap { get; }

    public bool HasTreemap => Treemap is not null;

    /// <summary>Largest tab content (top files/folders + filters); null without a tree.</summary>
    public LargestTabViewModel? Largest { get; }

    public bool HasLargest => Largest is not null;

    /// <summary>Suggestions tab content (rule groups + selection); null without a tree.</summary>
    public SuggestionsTabViewModel? Suggestions { get; }

    public bool HasSuggestions => Suggestions is not null;

    /// <summary>Queue tab content (collected entries + cleanup flow); null without a tree.</summary>
    public QueueTabViewModel? Queue { get; }

    public bool HasQueue => Queue is not null;

    /// <summary>Index of the Queue tab inside the TabControl.</summary>
    public const int QueueTabIndex = 4;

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
