using System.Collections.ObjectModel;
using System.Globalization;
using Ballast.Core.Filters;
using Ballast.Core.Formatting;
using Ballast.Core.Scanning;

namespace Ballast.App.ViewModels;

/// <summary>
/// One row of the Largest tab's tables (top files / top folders). Read-only view
/// over a <see cref="SizeNode"/>; the rank is the row's 1-based position in the
/// filtered, size-descending list.
/// </summary>
public sealed class LargestRowViewModel
{
    private readonly LargestTabViewModel _owner;

    internal LargestRowViewModel(LargestTabViewModel owner, SizeNode node, int rank)
    {
        _owner = owner;
        Node = node;
        Rank = rank;
        LocateCommand = new RelayCommand(() => _owner.Locate(this));
    }

    public SizeNode Node { get; }

    /// <summary>1-based position in the current (filtered) top list.</summary>
    public int Rank { get; }

    public bool IsFolder => Node.IsDirectory;

    public string Name => Node.Name;

    public string PathText => Node.FullPath;

    public string SizeText => DisplayFormat.FormatSize(Node.TotalSize);

    /// <summary>Exact byte count for the row tooltip.</summary>
    public string SizeToolTip =>
        Node.TotalSize.ToString("N0", CultureInfo.InvariantCulture) + " bytes";

    public string ModifiedText => TreeTabViewModel.FormatModified(Node.ModifiedUtc);

    public RelayCommand LocateCommand { get; }
}

/// <summary>One applied-filter chip with its remove button.</summary>
public sealed class FilterChipViewModel
{
    public FilterChipViewModel(LargestTabViewModel owner, string label, string kind)
    {
        Label = label;
        RemoveCommand = new RelayCommand(() => owner.RemoveChip(kind));
    }

    public string Label { get; }

    public RelayCommand RemoveCommand { get; }
}

/// <summary>
/// Largest tab content over a scanned <see cref="SizeNode"/> tree: top-100 files and
/// top-50 folders tables plus the extension / min-size / min-age filter chips. Filters
/// are pure read-only views over the cached tree (Core <see cref="LargestQuery"/>);
/// applying them never re-scans. Filtered totals cover all matching entries, not only
/// the visible top rows, so CLI and App show identical totals.
/// </summary>
public sealed class LargestTabViewModel : ViewModelBase
{
    private const int TopFilesCount = 100;
    private const int TopFoldersCount = 50;

    private readonly SizeNode _root;
    private readonly Func<DateTimeOffset> _asOf;
    private NodeFilter _applied = NodeFilter.None;

    private string _extensionText = "";
    private string _minSizeText = "";
    private string _minAgeText = "";
    private string _errorText = "";
    private IReadOnlyList<LargestRowViewModel> _files = [];
    private IReadOnlyList<LargestRowViewModel> _folders = [];

    public LargestTabViewModel(
        SizeNode root,
        Action<SizeNode>? locate = null,
        Func<DateTimeOffset>? asOf = null)
    {
        _root = root;
        _asOf = asOf ?? (() => DateTimeOffset.UtcNow);
        _locate = locate;
        ApplyFiltersCommand = new RelayCommand(ApplyFilters, () => true);
        Refresh();
    }

    private readonly Action<SizeNode>? _locate;

    public RelayCommand ApplyFiltersCommand { get; }

    /// <summary>Current applied filter (empty when no chips are active).</summary>
    public NodeFilter AppliedFilter => _applied;

    /// <summary>Filter criteria as "key=value" expressions, for the Tree-tab indicator and chips.</summary>
    public string AppliedDescription
    {
        get
        {
            var parts = new List<string>();
            if (_applied.Extension is { } extension)
            {
                parts.Add($"ext={new NodeFilter(Extension: extension).ExtensionDisplay}");
            }

            if (_applied.MinSize is { } minSize)
            {
                parts.Add($"size>={DisplayFormat.FormatSize(minSize)}");
            }

            if (_applied.MinAge is { } minAge)
            {
                parts.Add($"age>={FormatAge(minAge)}");
            }

            return string.Join(", ", parts);
        }
    }

    public IReadOnlyList<LargestRowViewModel> Files => _files;

    public IReadOnlyList<LargestRowViewModel> Folders => _folders;

    public string FilesTotalText { get; private set; } = "";

    public string FoldersTotalText { get; private set; } = "";

    public ObservableCollection<FilterChipViewModel> Chips { get; } = [];

    public bool HasChips => Chips.Count > 0;

    public string ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                RaisePropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => _errorText.Length > 0;

    public string ExtensionText
    {
        get => _extensionText;
        set => SetProperty(ref _extensionText, value);
    }

    public string MinSizeText
    {
        get => _minSizeText;
        set => SetProperty(ref _minSizeText, value);
    }

    public string MinAgeText
    {
        get => _minAgeText;
        set => SetProperty(ref _minAgeText, value);
    }

    /// <summary>Applies the three filter fields; a parse error keeps the previous filter.</summary>
    public void ApplyFilters()
    {
        try
        {
            var expressions = new List<string>();
            if (ExtensionText.Trim().Length > 0)
            {
                expressions.Add($"ext={ExtensionText.Trim()}");
            }

            if (MinSizeText.Trim().Length > 0)
            {
                expressions.Add($"size>={MinSizeText.Trim()}");
            }

            if (MinAgeText.Trim().Length > 0)
            {
                expressions.Add($"age>={MinAgeText.Trim()}");
            }

            SetApplied(FilterParser.Parse(expressions));
            ErrorText = "";
        }
        catch (FormatException)
        {
            ErrorText = "Invalid filter — use e.g. ext=mp4, size>=100MB, age>=30d.";
        }
    }

    /// <summary>Removes one chip ("ext", "size" or "age") and re-applies the rest.</summary>
    public void RemoveChip(string kind)
    {
        switch (kind)
        {
            case "ext":
                ExtensionText = "";
                break;
            case "size":
                MinSizeText = "";
                break;
            case "age":
                MinAgeText = "";
                break;
        }

        ApplyFilters();
    }

    /// <summary>Locates a row in the Tree tab (delegated by the main view model).</summary>
    public void Locate(LargestRowViewModel row) => _locate?.Invoke(row.Node);

    private void SetApplied(NodeFilter filter)
    {
        _applied = filter;
        Refresh();
        RebuildChips();
        RaisePropertyChanged(nameof(AppliedDescription));
        RaisePropertyChanged(nameof(HasChips));
    }

    private void Refresh()
    {
        var asOfUtc = _asOf();
        _files = ToRows(LargestQuery.TopFiles(_root, TopFilesCount, _applied, asOfUtc));
        _folders = ToRows(LargestQuery.TopFolders(_root, TopFoldersCount, _applied, asOfUtc));
        var fileTotals = LargestQuery.FileTotals(_root, _applied, asOfUtc);
        var folderTotals = LargestQuery.FolderTotals(_root, _applied, asOfUtc);
        FilesTotalText = $"{fileTotals.Count.ToString("N0", CultureInfo.InvariantCulture)} files, "
            + DisplayFormat.FormatSize(fileTotals.Bytes);
        FoldersTotalText = $"{folderTotals.Count.ToString("N0", CultureInfo.InvariantCulture)} folders, "
            + DisplayFormat.FormatSize(folderTotals.Bytes);
        RaisePropertyChanged(nameof(Files));
        RaisePropertyChanged(nameof(Folders));
        RaisePropertyChanged(nameof(FilesTotalText));
        RaisePropertyChanged(nameof(FoldersTotalText));
    }

    private List<LargestRowViewModel> ToRows(IReadOnlyList<SizeNode> nodes)
    {
        var rows = new List<LargestRowViewModel>(nodes.Count);
        for (var i = 0; i < nodes.Count; i++)
        {
            rows.Add(new LargestRowViewModel(this, nodes[i], rank: i + 1));
        }

        return rows;
    }

    private void RebuildChips()
    {
        Chips.Clear();
        if (_applied.Extension is { } extension)
        {
            Chips.Add(new FilterChipViewModel(this, $"ext={new NodeFilter(Extension: extension).ExtensionDisplay}", "ext"));
        }

        if (_applied.MinSize is { } minSize)
        {
            Chips.Add(new FilterChipViewModel(this, $"size≥{DisplayFormat.FormatSize(minSize)}", "size"));
        }

        if (_applied.MinAge is { } minAge)
        {
            Chips.Add(new FilterChipViewModel(this, $"age≥{FormatAge(minAge)}", "age"));
        }
    }

    private static string FormatAge(TimeSpan age)
    {
        if (age.TotalDays >= 1)
        {
            return $"{age.TotalDays.ToString("0.#", CultureInfo.InvariantCulture)}d";
        }

        if (age.TotalHours >= 1)
        {
            return $"{age.TotalHours.ToString("0.#", CultureInfo.InvariantCulture)}h";
        }

        return $"{age.TotalMinutes.ToString("0.#", CultureInfo.InvariantCulture)}m";
    }
}
