using System.Windows;
using System.Windows.Threading;

namespace QuickProxy.App.Services;

/// <summary>
/// WPF dispatcher adapter. Every cross-thread notification is posted with
/// BeginInvoke/InvokeAsync; synchronous Dispatcher.Invoke is never used.
/// </summary>
public sealed class WpfDispatcher : IUiDispatcher
{
    private readonly Dispatcher _dispatcher;

    public WpfDispatcher()
        : this(System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher)
    {
    }

    public WpfDispatcher(Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _dispatcher = dispatcher;
    }

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            return;
        }

        _dispatcher.BeginInvoke(action, DispatcherPriority.Normal);
    }

    public Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            return Task.FromCanceled(new CancellationToken(canceled: true));
        }

        return _dispatcher.InvokeAsync(action, DispatcherPriority.Normal).Task;
    }
}
