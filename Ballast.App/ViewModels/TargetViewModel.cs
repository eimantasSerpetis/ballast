using System.Collections.ObjectModel;
using System.Windows.Input;
using Ballast.Core.Platform;

namespace Ballast.App.ViewModels;

/// <summary>One clickable chip on the Home screen: quick target or recent scan target.</summary>
public sealed class TargetChipViewModel : ViewModelBase
{
    public TargetChipViewModel(string label, string path, Action<string> startScan)
    {
        Label = label;
        Path = path;
        ScanCommand = new RelayCommand(() => startScan(Path));
    }

    public string Label { get; }

    public string Path { get; }

    public RelayCommand ScanCommand { get; }
}

/// <summary>
/// Screen 1: pick a drive or a browsed folder, then scan. The folder target overrides the
/// drive selection; picking a drive again clears the folder. Slice 15 added quick-target
/// chips for known folders (decision 47), recent targets (max 5, deduped, decision 47),
/// and double-click/Enter on a drive card starts the scan immediately.
/// </summary>
public sealed class TargetViewModel : ViewModelBase
{
    private readonly Action<string> _startScan;
    private readonly Func<Task<string?>> _browseFolder;
    private readonly Action<IReadOnlyList<string>>? _onRecentsChanged;
    private DriveRowViewModel? _selectedDrive;
    private string? _folderPath;

    public TargetViewModel(
        Action<string> startScan,
        Func<Task<string?>> browseFolder,
        IReadOnlyList<QuickTarget>? quickTargets = null,
        IReadOnlyList<string>? recentTargets = null,
        Action<IReadOnlyList<string>>? onRecentsChanged = null)
    {
        _startScan = startScan;
        _browseFolder = browseFolder;
        _onRecentsChanged = onRecentsChanged;
        ScanCommand = new RelayCommand(
            () => _startScan(ScanTarget!),
            () => ScanTarget is not null);
        BrowseCommand = new RelayCommand(
            () => _ = BrowseAsync());

        foreach (var target in quickTargets ?? [])
        {
            QuickTargets.Add(new TargetChipViewModel(target.Label, target.Path, _startScan));
        }

        foreach (var path in recentTargets ?? [])
        {
            Recents.Add(new TargetChipViewModel(path, path, _startScan));
        }
    }

    public ObservableCollection<DriveRowViewModel> Drives { get; } = [];

    /// <summary>Known-folder chips (Downloads, Documents, Desktop, profile root) — only existing ones were added.</summary>
    public ObservableCollection<TargetChipViewModel> QuickTargets { get; } = [];

    /// <summary>Recent scan targets, newest first, max 5, no duplicates (decision 47).</summary>
    public ObservableCollection<TargetChipViewModel> Recents { get; } = [];

    public DriveRowViewModel? SelectedDrive
    {
        get => _selectedDrive;
        set
        {
            if (SetProperty(ref _selectedDrive, value) && value is not null)
            {
                FolderPath = null;
            }
        }
    }

    /// <summary>Browsed folder target; null when a drive is selected instead.</summary>
    public string? FolderPath
    {
        get => _folderPath;
        private set
        {
            if (SetProperty(ref _folderPath, value))
            {
                RaisePropertyChanged(nameof(TargetDisplay));
                ScanCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>The path a scan would run on right now, or null when nothing is selected.</summary>
    public string? ScanTarget => FolderPath ?? SelectedDrive?.RootPath;

    public string TargetDisplay => ScanTarget is null ? string.Empty : $"Will scan: {ScanTarget}";

    public RelayCommand ScanCommand { get; }

    public RelayCommand BrowseCommand { get; }

    public void AddDrive(DriveRowViewModel drive) => Drives.Add(drive);

    /// <summary>Starts the scan of a drive card immediately (double-click / Enter path).</summary>
    public void ScanDrive(DriveRowViewModel drive) => _startScan(drive.RootPath);

    /// <summary>
    /// Records a started scan as a recent target: deduped case-insensitively, newest first,
    /// capped at 5 (decision 47). Notifies persistence via the callback given at construction.
    /// </summary>
    public void RecordRecent(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var existing = Recents.FirstOrDefault(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            Recents.Remove(existing);
        }
        Recents.Insert(0, new TargetChipViewModel(path, path, _startScan));
        while (Recents.Count > AppRecentLimit)
        {
            Recents.RemoveAt(Recents.Count - 1);
        }

        _onRecentsChanged?.Invoke([.. Recents.Select(c => c.Path)]);
    }

    /// <summary>Must match Core's AppSettings.MaxRecentTargets (kept in sync by tests).</summary>
    public const int AppRecentLimit = 5;

    private async Task BrowseAsync()
    {
        var path = await _browseFolder();
        if (!string.IsNullOrWhiteSpace(path))
        {
            SelectedDrive = null;
            FolderPath = path;
        }
    }
}
