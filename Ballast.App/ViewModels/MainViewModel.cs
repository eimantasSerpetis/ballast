using System.Collections.ObjectModel;
using System.Globalization;
using Ballast.Core.Cleanup;
using Ballast.Core.Formatting;
using Ballast.Core.Platform;
using Ballast.Core.Scanning;
using Ballast.Platform;

namespace Ballast.App.ViewModels;

/// <summary>
/// Screen 3: scan-summary header with breadcrumb + [New scan]/[Re-scan] + skipped-items badge,
/// drive sidebar with the two-click scan flow (decision 46), and the five tabs. The cleanup
/// queue is passed in by the shell and survives every rescan (decision 46). Slice 15 added
/// the queue guard, compact-layout state, and the scrollable tab strip backing properties.
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private bool _isSkippedDetailsVisible;
    private bool _isCompactLayout;
    private bool _isSidebarExpanded = true;
    private DriveRowViewModel? _selectedSidebarDrive;
    private string? _pendingScanPath;
    private readonly Action<string>? _startScan;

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
        Action<string>? openLog = null,
        QueueTabViewModel? queue = null,
        Action? goHome = null,
        Action<string>? startScan = null)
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
        SummaryText = summary.SummaryText;
        Drives = [.. drives];
        Tree = treeRoot is null ? null : new TreeTabViewModel(treeRoot);
        Largest = treeRoot is null ? null : new LargestTabViewModel(treeRoot, LocateInTree);
        Suggestions = treeRoot is null ? null : new SuggestionsTabViewModel(treeRoot);
        Queue = queue
            ?? (treeRoot is null
                ? null
                : new QueueTabViewModel(platformServices, protectedPaths, dispatcher, actionLogPath, openLog));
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
        _startScan = startScan;
        ReScanCommand = reScan is null ? null : new RelayCommand(reScan);
        NewScanCommand = goHome is null ? null : new RelayCommand(goHome);
        ToggleSkippedDetailsCommand = new RelayCommand(
            () => IsSkippedDetailsVisible = !IsSkippedDetailsVisible);
        ToggleSidebarCommand = new RelayCommand(() => IsSidebarExpanded = !IsSidebarExpanded);
        ScanSelectedDriveCommand = new RelayCommand(ScanSelectedDrive, CanScanSelectedDrive);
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

    /// <summary>Header line 1: target, total size, file/dir counts and scan duration.</summary>
    public string SummaryText { get; }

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

    /// <summary>Returns to the Home screen (results discarded, queue kept); null when not wired.</summary>
    public RelayCommand? NewScanCommand { get; }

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

    /// <summary>Queue tab content; injected by the shell so it survives rescans (decision 46).</summary>
    public QueueTabViewModel? Queue { get; }

    public bool HasQueue => Queue is not null;

    /// <summary>Index of the Queue tab inside the tab strip.</summary>
    public const int QueueTabIndex = 4;

    /// <summary>Tab strip labels, in TabControl order.</summary>
    public IReadOnlyList<string> Tabs { get; } = ["Tree", "Treemap", "Largest", "Suggestions", "Queue"];

    /// <summary>Content view model of the active tab, or null when the tab has no content.</summary>
    public object? SelectedTabContent => SelectedTabIndex switch
    {
        0 => (object?)Tree,
        1 => Treemap,
        2 => Largest,
        3 => Suggestions,
        QueueTabIndex => Queue,
        _ => null,
    };

    /// <summary>Read-only filter indicator for the Tree tab, e.g. "Filters applied: ext=mp4".</summary>
    public string TreeFilterIndicatorText { get; private set; } = "";

    public bool HasTreeFilters => TreeFilterIndicatorText.Length > 0;

    private int _selectedTabIndex;

    /// <summary>Index of the active tab in the main window's tab strip (0 = Tree).</summary>
    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            if (SetProperty(ref _selectedTabIndex, value))
            {
                RaisePropertyChanged(nameof(SelectedTabContent));
            }
        }
    }

    // --- Sidebar two-click flow (decision 46) ------------------------------------------

    /// <summary>Sidebar drive highlighted by a click; the [Scan X:\] action appears for it.</summary>
    public DriveRowViewModel? SelectedSidebarDrive
    {
        get => _selectedSidebarDrive;
        set
        {
            if (SetProperty(ref _selectedSidebarDrive, value))
            {
                RaisePropertyChanged(nameof(HasSelectedSidebarDrive));
                ScanSelectedDriveCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasSelectedSidebarDrive => SelectedSidebarDrive is not null;

    /// <summary>Starts the scan of the selected sidebar drive, asking first when the queue is non-empty.</summary>
    public RelayCommand ScanSelectedDriveCommand { get; }

    /// <summary>The queue guard fires only when the cleanup queue holds pending entries (decision 46).</summary>
    public bool QueueGuardRequired => Queue is { HasEntries: true };

    /// <summary>Raised when the guarded scan needs the user's confirmation (view shows a dialog).</summary>
    public event Action? ScanConfirmationRequired;

    /// <summary>True while a guarded scan waits for <see cref="ResolveScanConfirmation"/>.</summary>
    public bool HasPendingScanConfirmation => _pendingScanPath is not null;

    /// <summary>Path of the guarded scan waiting for confirmation, or null.</summary>
    public string? PendingScanPath => _pendingScanPath;

    /// <summary>The confirmation dialog text, e.g. "Your queue (3 items) is kept."</summary>
    public string ConfirmationText =>
        $"Current results will be replaced. Your queue ({(Queue?.Entries.Count ?? 0).ToString(CultureInfo.InvariantCulture)} items) is kept.";

    /// <summary>Resolves the pending queue guard: proceed starts the scan, cancel drops it. The queue survives either way.</summary>
    public void ResolveScanConfirmation(bool proceed)
    {
        var path = _pendingScanPath;
        _pendingScanPath = null;
        RaisePropertyChanged(nameof(HasPendingScanConfirmation));
        if (proceed && path is not null)
        {
            StartScanFromSidebar(path);
        }
    }

    private bool CanScanSelectedDrive() => SelectedSidebarDrive is not null && _startScan is not null;

    private void ScanSelectedDrive()
    {
        var path = SelectedSidebarDrive?.RootPath;
        if (path is null || _startScan is null)
        {
            return;
        }

        if (QueueGuardRequired)
        {
            _pendingScanPath = path;
            RaisePropertyChanged(nameof(HasPendingScanConfirmation));
            ScanConfirmationRequired?.Invoke();
        }
        else
        {
            StartScanFromSidebar(path);
        }
    }

    private void StartScanFromSidebar(string path)
    {
        // Guard bookkeeping is cleared before handing off so a second command can't double-start.
        _pendingScanPath = null;
        RaisePropertyChanged(nameof(HasPendingScanConfirmation));
        _startScan?.Invoke(path);
    }

    // --- Responsive layout state (decision 49) -----------------------------------------

    /// <summary>Set by the view when the window is narrower than the ~800px breakpoint.</summary>
    public bool IsCompactLayout
    {
        get => _isCompactLayout;
        set
        {
            if (SetProperty(ref _isCompactLayout, value))
            {
                RaisePropertyChanged(nameof(ShowFullSidebar));
                RaisePropertyChanged(nameof(ShowSlimSidebar));
            }
        }
    }

    /// <summary>Sidebar strip toggle: expanded shows the full sidebar, collapsed the slim strip.</summary>
    public bool IsSidebarExpanded
    {
        get => _isSidebarExpanded;
        set
        {
            if (SetProperty(ref _isSidebarExpanded, value))
            {
                RaisePropertyChanged(nameof(ShowFullSidebar));
                RaisePropertyChanged(nameof(ShowSlimSidebar));
            }
        }
    }

    /// <summary>Full sidebar is visible normally, or when expanded out of the slim strip.</summary>
    public bool ShowFullSidebar => !IsCompactLayout || IsSidebarExpanded;

    /// <summary>Slim drive-letter strip appears only in compact layout with the sidebar collapsed.</summary>
    public bool ShowSlimSidebar => IsCompactLayout && !IsSidebarExpanded;

    public RelayCommand ToggleSidebarCommand { get; }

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
public sealed record ScanSummary(string RootPath, long Files, long Directories, long TotalBytes, long Skipped, TimeSpan Duration = default)
{
    public string StatsText =>
        $"{Files.ToString(CultureInfo.InvariantCulture)} files, {Directories.ToString(CultureInfo.InvariantCulture)} directories, "
        + $"{DisplayFormat.FormatSize(TotalBytes)}";

    /// <summary>Header line 1 per ui-design.md: target — size · files · folders · duration.</summary>
    public string SummaryText =>
        $"{RootPath} — {DisplayFormat.FormatSize(TotalBytes)} · "
        + $"{Files.ToString(CultureInfo.InvariantCulture)} files · {Directories.ToString(CultureInfo.InvariantCulture)} folders"
        + (Duration == default ? "" : $" · scanned in {DisplayFormat.FormatElapsed(Duration)}");
}
