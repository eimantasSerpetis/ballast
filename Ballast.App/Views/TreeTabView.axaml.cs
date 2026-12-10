using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ballast.App.ViewModels;

namespace Ballast.App.Views;

/// <summary>
/// Tree tab: virtualized flat row list. Keyboard: arrows/Home/End/PageUp/PageDown are the
/// ListBox's native navigation; Enter (and double-click) drills into the selected folder.
/// </summary>
public partial class TreeTabView : UserControl
{
    public TreeTabView()
    {
        InitializeComponent();
    }

    private void OnRowDoubleTapped(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TreeTabViewModel vm && RowsList.SelectedItem is TreeRowViewModel row)
        {
            vm.Open(row);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is TreeTabViewModel vm
            && RowsList.SelectedItem is TreeRowViewModel row
            && e.Key == Key.Enter)
        {
            vm.Open(row);
            e.Handled = true;
        }
    }
}
