using System.Collections.ObjectModel;
using System.Windows.Input;
using Ballast.Core.Platform;

namespace Ballast.App.ViewModels;

/// <summary>
/// Screen 1: pick a drive or a browsed folder, then scan. The folder target overrides the
/// drive selection; picking a drive again clears the folder.
/// </summary>
public sealed class TargetViewModel : ViewModelBase
{
    private readonly Action<string> _startScan;
    private readonly Func<Task<string?>> _browseFolder;
    private DriveRowViewModel? _selectedDrive;
    private string? _folderPath;

    public TargetViewModel(Action<string> startScan, Func<Task<string?>> browseFolder)
    {
        _startScan = startScan;
        _browseFolder = browseFolder;
        ScanCommand = new RelayCommand(
            () => _startScan(ScanTarget!),
            () => ScanTarget is not null);
        BrowseCommand = new RelayCommand(
            () => _ = BrowseAsync());
    }

    public ObservableCollection<DriveRowViewModel> Drives { get; } = [];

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
