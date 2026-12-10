using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ballast.App.ViewModels;

namespace Ballast.App.Views;

/// <summary>
/// Largest tab: top files/folders tables. Double-click (or Enter on the selected row)
/// locates the row in the Tree tab; the locate action is delegated to the view model,
/// so the behavior stays testable without UI.
/// </summary>
public partial class LargestTabView : UserControl
{
    public LargestTabView()
    {
        InitializeComponent();
    }

    private void OnRowDoubleTapped(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LargestTabViewModel vm && GetRow(e.Source) is { } row)
        {
            vm.Locate(row);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not LargestTabViewModel vm || e.Key != Key.Enter)
        {
            return;
        }

        var list = sender as ListBox;
        if (list?.SelectedItem is LargestRowViewModel row)
        {
            vm.Locate(row);
            e.Handled = true;
        }
    }

    private static LargestRowViewModel? GetRow(object? source) =>
        (source as Control)?.DataContext as LargestRowViewModel;
}
