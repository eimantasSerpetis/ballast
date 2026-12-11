using System.Collections.ObjectModel;
using Avalonia.Media;
using Ballast.Core.Formatting;
using Ballast.Core.Scanning;
using Ballast.Core.Visualization;

namespace Ballast.App.ViewModels;

/// <summary>One clickable crumb in the Treemap tab's local path strip.</summary>
public sealed class TreemapCrumbViewModel
{
    public TreemapCrumbViewModel(TreemapTabViewModel owner, string label, int chainIndex)
    {
        Label = label;
        GoCommand = new RelayCommand(() => owner.NavigateToBreadcrumb(chainIndex));
    }

    public string Label { get; }

    public RelayCommand GoCommand { get; }
}

/// <summary>
/// Treemap tab state: which folder's subtree is rendered. Navigation is shared with the
/// Tree tab by <see cref="MainViewModel"/> (single breadcrumb source of truth), so the
/// view model exposes <see cref="SetFolder"/> for that relay plus <see cref="ZoomRequested"/>
/// for its own interactions.
/// </summary>
public sealed class TreemapTabViewModel : ViewModelBase
{
    private readonly SizeNode _root;
    private SizeNode _currentFolder;

    public TreemapTabViewModel(SizeNode root)
    {
        _root = root;
        _currentFolder = root;
        RebuildBreadcrumb();
        Legend = [TreemapLegendItemViewModel.Folder, .. ExtensionCategoryClassifier.All.Select(c => new TreemapLegendItemViewModel(c))];
    }

    /// <summary>The folder whose subtree is currently rendered.</summary>
    public SizeNode CurrentFolder => _currentFolder;

    /// <summary>Raised when the user zooms into a folder (the shell relays it to the Tree tab).</summary>
    public event Action<SizeNode>? ZoomRequested;

    /// <summary>Repoints the treemap without raising <see cref="ZoomRequested"/> (used by the shared-breadcrumb relay).</summary>
    public void SetFolder(SizeNode folder)
    {
        if (SetProperty(ref _currentFolder, folder, nameof(CurrentFolder)))
        {
            RebuildBreadcrumb();
            RaisePropertyChanged(nameof(IsEmpty));
            RaisePropertyChanged(nameof(CurrentFolderPath));
        }
    }

    /// <summary>Click/Enter zoom: folders only; files do nothing.</summary>
    public void ZoomInto(SizeNode node)
    {
        if (!node.IsDirectory)
        {
            return;
        }

        SetFolder(node);
        ZoomRequested?.Invoke(node);
    }

    public void NavigateUp()
    {
        if (_currentFolder.Parent is { } parent)
        {
            ZoomInto(parent);
        }
    }

    public void NavigateToBreadcrumb(int chainIndex)
    {
        var chain = ChainToCurrent();
        if (chainIndex >= 0 && chainIndex < chain.Count)
        {
            ZoomInto(chain[chainIndex]);
        }
    }

    public ObservableCollection<TreemapCrumbViewModel> Breadcrumb { get; } = [];

    /// <summary>Static legend entries (one per category, plus the folder entry).</summary>
    public IReadOnlyList<TreemapLegendItemViewModel> Legend { get; }

    /// <summary>True when the current folder has nothing visible to draw.</summary>
    public bool IsEmpty => _currentFolder.Children.Count == 0 || _currentFolder.Children.All(c => c.TotalSize <= 0);

    public string CurrentFolderPath => _currentFolder.FullPath;

    private List<SizeNode> ChainToCurrent()
    {
        var chain = new List<SizeNode>();
        for (var node = _currentFolder; node is not null; node = node.Parent)
        {
            chain.Add(node);
        }

        chain.Reverse();
        return chain;
    }

    private void RebuildBreadcrumb()
    {
        Breadcrumb.Clear();
        var chain = ChainToCurrent();
        for (var i = 0; i < chain.Count; i++)
        {
            Breadcrumb.Add(new TreemapCrumbViewModel(this, chain[i].Name, i));
        }
    }
}

/// <summary>One legend row: category color swatch + display name (plus the folder entry).</summary>
public sealed class TreemapLegendItemViewModel
{
    public TreemapLegendItemViewModel(ExtensionCategory category)
    {
        Category = category;
        Label = ExtensionCategoryClassifier.DisplayName(category);
        IsFolder = false;
    }

    private TreemapLegendItemViewModel(string label)
    {
        Category = ExtensionCategory.Other;
        Label = label;
        IsFolder = true;
    }

    public static TreemapLegendItemViewModel Folder { get; } = new("Folder");

    public ExtensionCategory Category { get; }

    public string Label { get; }

    public bool IsFolder { get; }

    /// <summary>Legend swatch color (shared palette with the treemap control).</summary>
    public IBrush Swatch => IsFolder ? Controls.TreemapPalette.FolderFill : Controls.TreemapPalette.For(Category);

    /// <summary>Exact size shown in tooltips, formatted like the other tabs.</summary>
    public string SizeText(long bytes) => DisplayFormat.FormatSize(bytes);
}
