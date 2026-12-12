using Avalonia.Controls;
using Avalonia.Input;
using Ballast.App.ViewModels;

namespace Ballast.App.Views;

public partial class TargetView : UserControl
{
    public TargetView()
    {
        InitializeComponent();
        DriveList.AddHandler(DoubleTappedEvent, OnDriveListDoubleTapped);
        DriveList.AddHandler(KeyDownEvent, OnDriveListKeyDown);
    }

    private void OnDriveListDoubleTapped(object? sender, object e)
    {
        if (DataContext is TargetViewModel { SelectedDrive: { } drive })
        {
            ((TargetViewModel)DataContext).ScanDrive(drive);
        }
    }

    private void OnDriveListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter &&
            DataContext is TargetViewModel { SelectedDrive: { } drive })
        {
            ((TargetViewModel)DataContext).ScanDrive(drive);
            e.Handled = true;
        }
    }
}
