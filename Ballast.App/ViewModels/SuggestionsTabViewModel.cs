using System.Collections.ObjectModel;
using System.Globalization;
using Ballast.Core.Formatting;
using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Ballast.Core.Scanning;
using Ballast.Platform;

namespace Ballast.App.ViewModels;

/// <summary>One checkable suggestion item row (a matched file or folder subtree).</summary>
public sealed class SuggestionItemViewModel : ViewModelBase
{
    private bool _isChecked;

    public SuggestionItemViewModel(SuggestionItem item)
    {
        Item = item;
        PathText = item.FullPath;
        SizeText = DisplayFormat.FormatSize(item.Bytes);
        SizeToolTip = item.Bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes";
        DetailText = item.IsDirectory && item.EvidenceCount > 0
            ? $"{item.EvidenceCount.ToString("N0", CultureInfo.InvariantCulture)} files inside"
            : string.Empty;
    }

    internal SuggestionItem Item { get; }

    public string PathText { get; }

    public string SizeText { get; }

    public string SizeToolTip { get; }

    public string DetailText { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value))
            {
                CheckedChanged?.Invoke();
            }
        }
    }

    internal event Action? CheckedChanged;
}

/// <summary>One rule group: title, risk badge, per-rule "why" text, and its items.</summary>
public sealed class SuggestionGroupViewModel : ViewModelBase
{
    public SuggestionGroupViewModel(Suggestion suggestion)
    {
        Rule = suggestion.Rule;
        Title = suggestion.Rule.Description;
        WhyText = suggestion.Explanation;
        CountAndSizeText =
            $"{suggestion.Items.Count.ToString("N0", CultureInfo.InvariantCulture)} item(s), "
            + DisplayFormat.FormatSize(suggestion.TotalBytes);
        var displayItems = suggestion.Items;
        if (displayItems.Count > MaxDisplayedItems)
        {
            displayItems = displayItems.Take(MaxDisplayedItems).ToList();
            TruncatedText =
                $"… and {(suggestion.Items.Count - MaxDisplayedItems).ToString("N0", CultureInfo.InvariantCulture)} "
                + "more not listed (still counted in the totals).";
        }

        Items = [.. displayItems.Select(i => new SuggestionItemViewModel(i))];
        foreach (var item in Items)
        {
            item.CheckedChanged += () => CheckedChanged?.Invoke();
        }
    }

    internal const int MaxDisplayedItems = 200;

    internal CleanupRule Rule { get; }

    public SuggestionRisk Risk => Rule.Risk;

    public string Title { get; }

    public string WhyText { get; }

    public string CountAndSizeText { get; }

    public string RiskBadge => Rule.Risk switch
    {
        SuggestionRisk.Safe => "safe",
        SuggestionRisk.Review => "review",
        _ => "risky",
    };

    public bool IsSafe => Rule.Risk == SuggestionRisk.Safe;

    public bool IsReview => Rule.Risk == SuggestionRisk.Review;

    public bool IsRisky => Rule.Risk == SuggestionRisk.Risky;

    /// <summary>Inline warning shown for risky groups (never bulk-selectable).</summary>
    public string WarningText => IsRisky
        ? "Risky: deleting these items can cause data loss. Review every item individually."
        : string.Empty;

    public IReadOnlyList<SuggestionItemViewModel> Items { get; }

    public string? TruncatedText { get; }

    public bool HasTruncatedText => TruncatedText is not null;

    internal event Action? CheckedChanged;
}

/// <summary>One checked suggestion item plus the rule that produced it, for the queue hand-off.</summary>
public sealed record QueueAddition(SuggestionItem Item, CleanupRule Rule);

/// <summary>
/// Suggestions tab: rule-based cleanup suggestions grouped by rule, every checkbox
/// unchecked by default (decision 12), "Select all safe" checks only safe groups,
/// selected-totals bar, and "Add selected to queue" handing checked items to the
/// queue tab (slice 08).
/// </summary>
public sealed class SuggestionsTabViewModel : ViewModelBase
{
    private string _selectedTotalsText = "selected: 0 items, 0 B";
    private string _errorText = "";
    private bool _canAddToQueue;

    public SuggestionsTabViewModel(
        SizeNode root,
        Func<DateTimeOffset>? asOf = null,
        IReadOnlyList<CleanupRule>? rules = null,
        Func<IReadOnlyList<string>>? protectedPaths = null,
        IReadOnlyList<Suggestion>? suggestions = null)
    {
        SelectAllSafeCommand = new RelayCommand(SelectAllSafe);
        AddToQueueCommand = new RelayCommand(AddToQueue, () => _canAddToQueue);

        IReadOnlyList<Suggestion> computed;
        if (suggestions is not null)
        {
            computed = suggestions;
        }
        else
        {
            try
            {
                var ruleSet = rules ?? RuleSetLoader.LoadEmbedded();
                var paths = protectedPaths?.Invoke() ?? PlatformServices.Instance.GetProtectedPaths();
                computed = RuleEngine.Evaluate(root, ruleSet, (asOf ?? (() => DateTimeOffset.UtcNow))(), paths);
                ErrorText = "";
            }
            catch (RuleSetException ex)
            {
                // A broken rule set must be loud, not silent — surface it in the tab.
                ErrorText = $"Rule set error: {ex.Message}";
                computed = [];
            }
        }

        Groups = [.. computed.Select(s => new SuggestionGroupViewModel(s))];
        foreach (var group in Groups)
        {
            group.CheckedChanged += RecomputeSelectedTotals;
        }

        HasSuggestions = Groups.Count > 0;
        RecomputeSelectedTotals();
    }

    public ObservableCollection<SuggestionGroupViewModel> Groups { get; }

    public bool HasSuggestions { get; }

    public string EmptyText => "Nothing to suggest here.";

    public bool HasError => _errorText.Length > 0;

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    public RelayCommand SelectAllSafeCommand { get; }

    /// <summary>Enabled while any item is checked; hands checked items to the queue tab.</summary>
    public RelayCommand AddToQueueCommand { get; }

    /// <summary>True while any item is checked.</summary>
    public bool CanAddToQueue => _canAddToQueue;

    /// <summary>Raised once per click with every checked item and its rule.</summary>
    public event Action<IReadOnlyList<QueueAddition>>? AddToQueueRequested;

    private void AddToQueue()
    {
        var additions = new List<(SuggestionItemViewModel Item, QueueAddition Addition)>();
        foreach (var group in Groups)
        {
            foreach (var item in group.Items)
            {
                if (item.IsChecked)
                {
                    additions.Add((item, new QueueAddition(item.Item, group.Rule)));
                }
            }
        }

        if (additions.Count == 0)
        {
            return;
        }

        try
        {
            // Hand off first; only uncheck AFTER every handler returned without
            // throwing. If the hand-off fails the selection must survive so the
            // user can retry — no silent data loss (nothing stays pre-selected
            // in the queue either way).
            AddToQueueRequested?.Invoke([.. additions.Select(a => a.Addition)]);
        }
        catch (Exception ex)
        {
            ErrorText = $"Could not add to queue: {ex.Message}";
            return;
        }

        foreach (var (item, _) in additions)
        {
            item.IsChecked = false; // consumed
        }
    }

    public string SelectedTotalsText
    {
        get => _selectedTotalsText;
        private set => SetProperty(ref _selectedTotalsText, value);
    }

    /// <summary>Checks every item of safe-risk groups; review/risky items stay as they are.</summary>
    public void SelectAllSafe()
    {
        foreach (var group in Groups.Where(g => g.IsSafe))
        {
            foreach (var item in group.Items)
            {
                item.IsChecked = true;
            }
        }
    }

    private void RecomputeSelectedTotals()
    {
        var count = 0;
        long bytes = 0;
        foreach (var group in Groups)
        {
            foreach (var item in group.Items)
            {
                if (item.IsChecked)
                {
                    count++;
                    bytes += item.Item.Bytes;
                }
            }
        }

        SelectedTotalsText =
            $"selected: {count.ToString("N0", CultureInfo.InvariantCulture)} items, "
            + DisplayFormat.FormatSize(bytes);
        if (SetProperty(ref _canAddToQueue, count > 0, nameof(CanAddToQueue)))
        {
            AddToQueueCommand.RaiseCanExecuteChanged();
        }
    }
}
