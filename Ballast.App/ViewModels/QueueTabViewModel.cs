using System.Collections.ObjectModel;
using System.Globalization;
using Ballast.Core.Cleanup;
using Ballast.Core.Formatting;
using Ballast.Core.Platform;
using Ballast.Core.Rules;

namespace Ballast.App.ViewModels;

/// <summary>One queued item row: path, size, rule, risk badge, checkable for removal.</summary>
public sealed class QueueEntryViewModel : ViewModelBase
{
    private bool _isChecked;

    public QueueEntryViewModel(CleanupEntry entry, bool showCheckbox)
    {
        Entry = entry;
        ShowCheckbox = showCheckbox;
        PathText = entry.FullPath;
        SizeText = DisplayFormat.FormatSize(entry.Bytes);
        SizeToolTip = entry.Bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes";
        RuleText = entry.RuleDescription;
        RiskBadge = entry.Risk switch
        {
            SuggestionRisk.Safe => "safe",
            SuggestionRisk.Review => "review",
            _ => "risky",
        };
        DetailText = entry.IsDirectory ? "folder" : string.Empty;
    }

    public CleanupEntry Entry { get; }

    public bool ShowCheckbox { get; }

    public string PathText { get; }

    public string SizeText { get; }

    public string SizeToolTip { get; }

    public string RuleText { get; }

    public string RiskBadge { get; }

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

/// <summary>One per-item deletion/restore result row ("ok" / "failed: reason").</summary>
public sealed class CleanupResultRowViewModel
{
    public CleanupResultRowViewModel(CleanupItemResult result)
    {
        Result = result;
        PathText = result.Entry.FullPath;
        SizeText = DisplayFormat.FormatSize(result.Entry.Bytes);
        if (result.Success)
        {
            StatusText = "ok";
            IsFailure = false;
            ErrorText = string.Empty;
        }
        else
        {
            StatusText = "failed";
            IsFailure = true;
            ErrorText = result.Error ?? "failed";
        }
    }

    internal CleanupItemResult Result { get; }

    public string PathText { get; }

    public string SizeText { get; }

    public string StatusText { get; }

    public bool IsFailure { get; }

    public string ErrorText { get; }
}

/// <summary>
/// The final review screen (pipeline step 2, dry-run view): item count, total size,
/// per-risk breakdown and the per-item list. Items that do not fit the volume's trash
/// are separated into a distinct "will be PERMANENTLY deleted" section that needs its
/// own checkbox + button; the normal confirm cannot delete them.
/// </summary>
public sealed class ReviewViewModel : ViewModelBase
{
    private bool _isPermanentConfirmed;

    public ReviewViewModel(IReadOnlyList<CleanupEntry> entries, Func<string, TrashQuota?> quotaForVolume)
    {
        var verdicts = TrashQuotaEvaluator.Evaluate(entries, quotaForVolume);
        TrashEntries = [.. verdicts.Where(v => !v.Permanent).Select(v => v.Entry)];
        PermanentEntries = [.. verdicts.Where(v => v.Permanent).Select(v => v.Entry)];

        TrashItems = [.. TrashEntries.Select(e => new QueueEntryViewModel(e, showCheckbox: false))];
        PermanentItems = [.. PermanentEntries.Select(e => new QueueEntryViewModel(e, showCheckbox: false))];

        var totals = CleanupTotals.Compute(entries);
        TotalsText = totals.BreakdownText;
        var trashTotals = CleanupTotals.Compute(TrashEntries);
        var permanentTotals = CleanupTotals.Compute(PermanentEntries);
        TrashTotalsText = $"{TrashEntries.Count.ToString("N0", CultureInfo.InvariantCulture)} item(s), "
            + DisplayFormat.FormatSize(trashTotals.TotalBytes);
        PermanentTotalsText = $"{PermanentEntries.Count.ToString("N0", CultureInfo.InvariantCulture)} item(s), "
            + DisplayFormat.FormatSize(permanentTotals.TotalBytes);

        DeleteToTrashCommand = new RelayCommand(
            () => Confirmed?.Invoke(false),
            () => TrashEntries.Count > 0);
        DeletePermanentlyCommand = new RelayCommand(
            () => Confirmed?.Invoke(true),
            () => _isPermanentConfirmed && PermanentEntries.Count > 0);
        CancelCommand = new RelayCommand(() => Cancelled?.Invoke());
    }

    public IReadOnlyList<QueueEntryViewModel> TrashItems { get; }

    public IReadOnlyList<QueueEntryViewModel> PermanentItems { get; }

    internal IReadOnlyList<CleanupEntry> TrashEntries { get; }

    internal IReadOnlyList<CleanupEntry> PermanentEntries { get; }

    public bool HasPermanentItems => PermanentEntries.Count > 0;

    public string TotalsText { get; }

    public string TrashTotalsText { get; }

    public string PermanentTotalsText { get; }

    /// <summary>Inline warning for the permanent section — distinct and explicit.</summary>
    public string PermanentWarningText =>
        "These items do not fit in the recycle bin. If confirmed, they are PERMANENTLY deleted and cannot be undone.";

    public bool IsPermanentConfirmed
    {
        get => _isPermanentConfirmed;
        set
        {
            if (SetProperty(ref _isPermanentConfirmed, value))
            {
                DeletePermanentlyCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public RelayCommand DeleteToTrashCommand { get; }

    public RelayCommand DeletePermanentlyCommand { get; }

    public RelayCommand CancelCommand { get; }

    internal event Action<bool>? Confirmed;

    internal event Action? Cancelled;
}

/// <summary>
/// Queue tab (ui-design.md "Queue tab + cleanup flow"): collected entries with totals,
/// the final review screen, deletion progress with per-item results, and a done summary
/// with best-effort per-entry Undo and an action-log shortcut.
/// </summary>
public sealed class QueueTabViewModel : ViewModelBase
{
    private readonly IPlatformServices _platform;
    private readonly IProtectedPathSource _protectedPaths;
    private readonly Func<DateTimeOffset> _now;
    private readonly IUiDispatcher _dispatcher;
    private readonly Action<string>? _openLog;
    private readonly ActionLog _log;
    private CleanupRunResult? _lastRun;
    private long _freedBytes;

    private string _totalsText = "0 items, 0 B";
    private string _doneText = "";
    private string _errorText = "";
    private bool _hasUndoableItems;

    public QueueTabViewModel(
        IPlatformServices platform,
        IProtectedPathSource protectedPaths,
        IUiDispatcher dispatcher,
        string actionLogPath,
        Action<string>? openLog = null,
        Func<DateTimeOffset>? now = null)
    {
        _platform = platform;
        _protectedPaths = protectedPaths;
        _dispatcher = dispatcher;
        _openLog = openLog;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _log = new ActionLog(actionLogPath);

        Entries = [];
        Results = [];
        ReviewCommand = new RelayCommand(BuildReview, () => Entries.Count > 0);
        CancelReviewCommand = new RelayCommand(ShowReady);
        RemoveSelectedCommand = new RelayCommand(RemoveSelected, () => Entries.Any(e => e.IsChecked));
        ClearCommand = new RelayCommand(() => ReplaceEntries([]), () => Entries.Count > 0);
        UndoCommand = new RelayCommand(UndoLastRun, () => _hasUndoableItems);
        OpenLogCommand = new RelayCommand(() => _openLog?.Invoke(_log.FilePath));
        BackToQueueCommand = new RelayCommand(BackToQueue);
    }

    public string ActionLogPath => _log.FilePath;

    public ObservableCollection<QueueEntryViewModel> Entries { get; }

    public ObservableCollection<CleanupResultRowViewModel> Results { get; }

    public ReviewViewModel? Review { get; private set; }

    public bool HasReview => Review is not null;

    public RelayCommand ReviewCommand { get; }

    public RelayCommand CancelReviewCommand { get; }

    public RelayCommand RemoveSelectedCommand { get; }

    public RelayCommand ClearCommand { get; }

    public RelayCommand UndoCommand { get; }

    public RelayCommand OpenLogCommand { get; }

    public RelayCommand BackToQueueCommand { get; }

    public string TotalsText
    {
        get => _totalsText;
        private set => SetProperty(ref _totalsText, value);
    }

    public string DoneText
    {
        get => _doneText;
        private set => SetProperty(ref _doneText, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    public bool HasResults => Results.Count > 0;

    public bool HasEntries => Entries.Count > 0;

    public bool HasUndoableItems
    {
        get => _hasUndoableItems;
        private set => SetProperty(ref _hasUndoableItems, value);
    }

    private CleanupPhase _phase = CleanupPhase.Ready;

    public bool IsReady => _phase == CleanupPhase.Ready;

    public bool IsReview => _phase == CleanupPhase.Review;

    public bool IsDeleting => _phase == CleanupPhase.Deleting;

    public bool IsDone => _phase == CleanupPhase.Done;

    public bool IsBusy => _phase == CleanupPhase.Deleting;

    /// <summary>Visibility of the per-item results panel (deleting or done).</summary>
    public bool ShowResultsPanel => HasResults || IsDeleting || IsDone;

    public string EmptyText =>
        "Nothing in the queue. Select suggestions on the Suggestions tab and add them here.";

    public string DeletingText => "Deleting…";

    public string UndoingText => "Restoring…";

    /// <summary>Adds entries to the queue, deduplicating overlapping rules by path.</summary>
    public void AddEntries(IEnumerable<CleanupEntry> entries)
    {
        if (IsBusy)
        {
            return;
        }

        var combined = Entries.Select(row => row.Entry).Concat(entries);
        ReplaceEntries(CleanupQueueBuilder.Build(combined));
    }

    private void ReplaceEntries(IReadOnlyList<CleanupEntry> entries)
    {
        Entries.Clear();
        foreach (var entry in entries)
        {
            var row = new QueueEntryViewModel(entry, showCheckbox: true);
            row.CheckedChanged += () => RemoveSelectedCommand.RaiseCanExecuteChanged();
            Entries.Add(row);
        }

        var totals = CleanupTotals.Compute(entries);
        TotalsText = totals.BreakdownText;
        RaisePropertyChanged(nameof(HasEntries));
    }

    private void BuildReview()
    {
        Review = new ReviewViewModel(
            [.. Entries.Select(row => row.Entry)],
            volumeRoot => _platform.GetTrashQuota(volumeRoot));
        Review.Confirmed += StartDeletion;
        Review.Cancelled += ShowReady;
        RaisePropertyChanged(nameof(Review));
        _phase = CleanupPhase.Review;
        RaisePropertyChanged(string.Empty); // refresh all phase flags at once
    }

    private void ShowReady()
    {
        Review = null;
        RaisePropertyChanged(nameof(Review));
        _phase = CleanupPhase.Ready;
        RaisePropertyChanged(string.Empty);
    }

    internal void StartDeletion(bool permanent)
    {
        var review = Review;
        if (review is null || IsBusy)
        {
            return;
        }

        var entries = permanent ? review.PermanentEntries : review.TrashEntries;
        if (entries.Count == 0)
        {
            return;
        }

        ErrorText = "";
        Results.Clear();
        RaisePropertyChanged(nameof(HasResults));
        _phase = CleanupPhase.Deleting;
        RaisePropertyChanged(string.Empty);

        var executor = new CleanupExecutor(_platform, _protectedPaths, _log, _now);
        var progress = new Progress<CleanupItemResult>(result =>
        {
            Results.Add(new CleanupResultRowViewModel(result));
            RaisePropertyChanged(nameof(HasResults));
        });

        _ = Task.Run(() => permanent
                ? executor.DeletePermanently(entries, confirmed: true, progress)
                : executor.DeleteToTrash(entries, progress),
            CancellationToken.None)
            .ContinueWith(t => _dispatcher.Post(() => OnDeletionFinished(t)), TaskScheduler.Default);
    }

    private void OnDeletionFinished(Task<CleanupRunResult> task)
    {
        if (!task.IsCompletedSuccessfully)
        {
            ErrorText = $"Deletion failed: {task.Exception?.GetBaseException().Message}";
            _phase = CleanupPhase.Ready;
            Review = null;
            RaisePropertyChanged(nameof(Review));
            RaisePropertyChanged(string.Empty);
            return;
        }

        _lastRun = task.Result;
        _freedBytes += _lastRun.FreedBytes;
        DoneText = $"Freed {DisplayFormat.FormatSize(_freedBytes)}";
        HasUndoableItems = CleanupExecutor.RestorableItems(_lastRun).Count > 0;
        UndoCommand.RaiseCanExecuteChanged();
        _phase = CleanupPhase.Done;
        RaisePropertyChanged(string.Empty);
    }

    private void UndoLastRun()
    {
        if (_lastRun is null || IsBusy || CleanupExecutor.RestorableItems(_lastRun).Count == 0)
        {
            return;
        }

        _phase = CleanupPhase.Deleting;
        RaisePropertyChanged(string.Empty);

        var executor = new CleanupExecutor(_platform, _protectedPaths, _log, _now);
        var progress = new Progress<CleanupItemResult>(result =>
        {
            Results.Add(new CleanupResultRowViewModel(result));
            RaisePropertyChanged(nameof(HasResults));
        });

        _ = Task.Run(() => executor.Undo(_lastRun!.Items, progress), CancellationToken.None)
            .ContinueWith(t => _dispatcher.Post(() => OnUndoFinished(t)), TaskScheduler.Default);
    }

    private void OnUndoFinished(Task<CleanupRunResult> task)
    {
        if (!task.IsCompletedSuccessfully)
        {
            ErrorText = $"Undo failed: {task.Exception?.GetBaseException().Message}";
            _phase = CleanupPhase.Done;
            RaisePropertyChanged(string.Empty);
            return;
        }

        var run = task.Result;
        var restoredBytes = run.Items.Where(i => i.Success).Sum(i => i.Entry.Bytes);
        _freedBytes = Math.Max(0, _freedBytes - restoredBytes);
        DoneText = $"Freed {DisplayFormat.FormatSize(_freedBytes)}";
        HasUndoableItems = false;
        UndoCommand.RaiseCanExecuteChanged();
        _phase = CleanupPhase.Done;
        RaisePropertyChanged(string.Empty);
    }

    private void BackToQueue()
    {
        // Failed or blocked items stay in the queue for a retry; the rest is gone.
        var remaining = Results
            .Where(r => !r.Result.Success)
            .Select(r => r.Result.Entry)
            .ToList();
        ReplaceEntries(remaining);
        Results.Clear();
        RaisePropertyChanged(nameof(HasResults));
        Review = null;
        RaisePropertyChanged(nameof(Review));
        _lastRun = null;
        HasUndoableItems = false;
        UndoCommand.RaiseCanExecuteChanged();
        _phase = CleanupPhase.Ready;
        RaisePropertyChanged(string.Empty);
    }

    private void RemoveSelected()
    {
        var kept = Entries.Where(e => !e.IsChecked).Select(e => e.Entry).ToList();
        ReplaceEntries(kept);
    }
}
