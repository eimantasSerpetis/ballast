using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Ballast.App.ViewModels;

namespace Ballast.App.Views;

public partial class ProgressView : UserControl
{
    private DispatcherTimer? _timer;

    public ProgressView()
    {
        InitializeComponent();
        DetachedFromVisualTree += (_, _) => _timer?.Stop();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        // Keeps the elapsed clock ticking between scan snapshots without flooding the UI.
        _timer?.Stop();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) =>
        {
            if (DataContext is ProgressViewModel viewModel)
            {
                viewModel.Tick();
            }
        });
        _timer.Start();
    }
}
