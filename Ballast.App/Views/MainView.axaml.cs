using Avalonia.Controls;
using Ballast.App.ViewModels;

namespace Ballast.App.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
    }

    /// <summary>Compact breakpoint (decision 49): below ~800px the sidebar collapses.</summary>
    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.IsCompactLayout = e.NewSize.Width < 800;
        }
    }
}
