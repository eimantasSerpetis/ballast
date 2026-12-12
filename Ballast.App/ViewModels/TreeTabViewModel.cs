using System.Collections.ObjectModel;
using System.Globalization;
using Ballast.Core.Formatting;
using Ballast.Core.Scanning;

namespace Ballast.App.ViewModels;

/// <summary>
/// One visible row of the Tree tab: a flattened view of a <see cref="SizeNode"/> at its
/// depth in the expanded tree. Immutable except for expansion state, which only changes
/// through a full row-list rebuild driven by <see cref="TreeTabViewModel"/>.
/// </summary>
public sealed class TreeRowViewModel
{
    private readonly TreeTabViewModel _owner;

    internal TreeRowViewModel(
        TreeTabViewModel owner,
        SizeNode node,
        int depth,
        SizeNode parentNode,
        bool isExpanded,
        string fileCountText)
    {
        _owner = owner;
        Node = node;
        Depth = depth;
        IsExpanded = isExpanded;
        FileCountText = fileCountText;
        PercentOfParentText = ComputePercentOfParent(node, parentNode);
        ToggleCommand = new RelayCommand(
            () => owner.Toggle(this),
            () => HasChildren);
    }

    public SizeNode Node { get; }

    /// <summary>Indentation level below the tab's current folder (0 = direct child).</summary>
    public int Depth { get; }

    public bool IsFolder => Node.IsDirectory;

    /// <summary>False for reparse points and leaf folders: nothing to expand.</summary>
    public bool HasChildren => Node.IsDirectory && Node.Children.Count > 0;

    public bool IsExpanded { get; }

    public string Name => Node.Name;

    public string SizeText => DisplayFormat.FormatSize(Node.TotalSize);

    /// <summary>Exact byte count for the row tooltip.</summary>
    public string SizeToolTip =>
        Node.TotalSize.ToString("N0", CultureInfo.InvariantCulture) + " bytes";

    /// <summary>Share of the direct parent folder's total size, e.g. "12.3%".</summary>
    public string PercentOfParentText { get; }

    public string FileCountText { get; }

    public string ModifiedText => TreeTabViewModel.FormatModified(Node.ModifiedUtc);

    /// <summary>Pixels of indent for the row's leading spacer column.</summary>
    public double Indent => Depth * 16d;

    public RelayCommand ToggleCommand { get; }

    private static string ComputePercentOfParent(SizeNode node, SizeNode parentNode)
    {
        var parentSize = parentNode.TotalSize;
        if (parentSize <= 0)
        {
            return "0%";
        }

        var percent = (double)node.TotalSize / parentSize * 100d;
        return percent.ToString("0.#", CultureInfo.InvariantCulture) + "%";
    }
}

/// <summary>One clickable crumb in the Tree tab's breadcrumb path.</summary>
public sealed class BreadcrumbSegmentViewModel
{
    public BreadcrumbSegmentViewModel(TreeTabViewModel owner, string label, int chainIndex)
    {
        Label = label;
        GoCommand = new RelayCommand(() => owner.NavigateToBreadcrumb(chainIndex));
    }

    public string Label { get; }

    public RelayCommand GoCommand { get; }
}

/// <summary>
/// Tree tab content over a scanned <see cref="SizeNode"/> tree: a flat, virtualized row
/// list (Avalonia <c>ListBox</c> virtualizes flat lists reliably; <c>TreeView</c> does not),
/// sorted by size descending with deterministic ordinal name tie-breaks. Children are
/// sorted lazily — only folders that become visible are sorted, and the result is cached.
/// Expansion state and the current drill-down folder survive tab switches because the
/// view model instance lives as long as the main window.
/// </summary>
public sealed class TreeTabViewModel : ViewModelBase
{
    private readonly SizeNode _root;
    private readonly HashSet<SizeNode> _expanded = new();
    private readonly Dictionary<SizeNode, List<SizeNode>> _sortedChildrenCache = [];
    private readonly Dictionary<SizeNode, long> _fileCountCache = [];
    private SizeNode _currentFolder;
    private TreeRowViewModel? _selectedRow;
    private SizeNode? _selectedNode;
    private IReadOnlyList<TreeRowViewModel> _rows = [];

    public TreeTabViewModel(SizeNode root)
    {
        _root = root;
        _currentFolder = root;
        RebuildRows();
        RebuildBreadcrumb();
    }

    /// <summary>The folder whose subtree is currently displayed (drill-down target).</summary>
    public SizeNode CurrentFolder => _currentFolder;

    public string CurrentFolderPath => _currentFolder.FullPath;

    public IReadOnlyList<TreeRowViewModel> Rows => _rows;

    public bool IsEmpty => _rows.Count == 0;

    public ObservableCollection<BreadcrumbSegmentViewModel> Breadcrumb { get; } = [];

    /// <summary>Index of the current folder within the breadcrumb (last position); -1 when empty.</summary>
    public int CurrentChainIndex
    {
        get
        {
            var index = 0;
            for (var node = _currentFolder; node?.Parent is not null; node = node.Parent)
            {
                index++;
            }

            return index;
        }
    }

    /// <summary>
    /// Compact-layout dropdown binding (decision 49): reading yields the current position,
    /// writing navigates to that breadcrumb segment (ComboBox SelectedIndex TwoWay).
    /// </summary>
    public int SelectedBreadcrumbIndex
    {
        get => CurrentChainIndex;
        set => NavigateToBreadcrumb(value);
    }

    public TreeRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (SetProperty(ref _selectedRow, value))
            {
                _selectedNode = value?.Node;
            }
        }
    }

    /// <summary>Expands or collapses a folder row (no-op for files or empty folders).</summary>
    public void Toggle(TreeRowViewModel row)
    {
        if (!row.HasChildren)
        {
            return;
        }

        if (row.IsExpanded)
        {
            _expanded.Remove(row.Node);
        }
        else
        {
            _expanded.Add(row.Node);
        }

        RebuildRows();
    }

    /// <summary>Drills into a folder row (Enter / double-click); files do nothing.</summary>
    public void Open(TreeRowViewModel row)
    {
        if (row.IsFolder)
        {
            NavigateInto(row.Node);
        }
    }

    /// <summary>Makes <paramref name="folder"/> the displayed subtree root.</summary>
    public void NavigateInto(SizeNode folder)
    {
        _currentFolder = folder;
        RebuildRows();
        RebuildBreadcrumb();
    }

    /// <summary>Navigates to a breadcrumb position: 0 = scanned root, N = current folder.</summary>
    public void NavigateToBreadcrumb(int chainIndex)
    {
        var node = ChainToCurrent().ElementAtOrDefault(chainIndex);
        if (node is not null)
        {
            NavigateInto(node);
        }
    }

    /// <summary>Walks from the scanned root down to the current folder.</summary>
    private IEnumerable<SizeNode> ChainToCurrent()
    {
        var chain = new List<SizeNode>();
        for (var node = _currentFolder; node is not null; node = node.Parent)
        {
            chain.Add(node);
        }

        chain.Reverse();
        return chain;
    }

    private void RebuildRows()
    {
        var rows = new List<TreeRowViewModel>();
        AppendChildren(rows, _currentFolder, depth: 0);
        _rows = rows;
        RaisePropertyChanged(nameof(Rows));
        RaisePropertyChanged(nameof(IsEmpty));

        // Keep the selected node selected when it is still visible after a rebuild.
        var restored = _selectedNode is null
            ? null
            : rows.FirstOrDefault(r => ReferenceEquals(r.Node, _selectedNode));
        if (!ReferenceEquals(restored, _selectedRow))
        {
            _selectedRow = restored;
            RaisePropertyChanged(nameof(SelectedRow));
        }
    }

    private void AppendChildren(List<TreeRowViewModel> rows, SizeNode folder, int depth)
    {
        foreach (var child in SortedChildren(folder))
        {
            var isExpanded = child.IsDirectory && _expanded.Contains(child);
            var row = new TreeRowViewModel(
                this,
                child,
                depth,
                parentNode: folder,
                isExpanded,
                FileCountText(child));
            rows.Add(row);
            if (isExpanded)
            {
                AppendChildren(rows, child, depth + 1);
            }
        }
    }

    /// <summary>Children sorted by total size desc, ordinal name asc on ties; cached per folder.</summary>
    private IReadOnlyList<SizeNode> SortedChildren(SizeNode folder)
    {
        if (_sortedChildrenCache.TryGetValue(folder, out var cached))
        {
            return cached;
        }

        var sorted = new List<SizeNode>(folder.Children);
        sorted.Sort((a, b) =>
        {
            var bySize = b.TotalSize.CompareTo(a.TotalSize);
            return bySize != 0 ? bySize : string.CompareOrdinal(a.Name, b.Name);
        });
        _sortedChildrenCache[folder] = sorted;
        return sorted;
    }

    private string FileCountText(SizeNode node) =>
        CountFiles(node).ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Files in the subtree (1 for a file row); cached per folder.</summary>
    private long CountFiles(SizeNode node)
    {
        if (_fileCountCache.TryGetValue(node, out var cached))
        {
            return cached;
        }

        long count;
        if (!node.IsDirectory)
        {
            count = 1;
        }
        else
        {
            count = 0;
            foreach (var child in node.Children)
            {
                count += CountFiles(child);
            }
        }

        _fileCountCache[node] = count;
        return count;
    }

    private void RebuildBreadcrumb()
    {
        Breadcrumb.Clear();
        var chain = ChainToCurrent().ToList();
        for (var i = 0; i < chain.Count; i++)
        {
            Breadcrumb.Add(new BreadcrumbSegmentViewModel(this, chain[i].Name, i));
        }

        // Keep the compact-layout dropdown (decision 49) in sync with the current position.
        RaisePropertyChanged(nameof(CurrentChainIndex));
        RaisePropertyChanged(nameof(SelectedBreadcrumbIndex));
    }

    internal static string FormatModified(DateTimeOffset modifiedUtc) =>
        modifiedUtc == DateTimeOffset.MinValue
            ? "—"
            : modifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
