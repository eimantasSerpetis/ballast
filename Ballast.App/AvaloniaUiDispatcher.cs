using Avalonia.Threading;
using Ballast.App.ViewModels;

namespace Ballast.App;

/// <summary>Posts work to the Avalonia UI thread; the only Avalonia-aware piece the shell view model needs.</summary>
internal sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    public static AvaloniaUiDispatcher Instance { get; } = new();

    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
