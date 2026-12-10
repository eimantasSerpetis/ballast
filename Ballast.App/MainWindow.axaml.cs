using Avalonia.Controls;
using Ballast.App.ViewModels;

namespace Ballast.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(ShellViewModel shell) : this()
    {
        DataContext = shell;
    }
}
