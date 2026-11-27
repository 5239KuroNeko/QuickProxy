namespace QuickProxy.App.Services;

public sealed class WpfAppShutdown : IAppShutdown
{
    private readonly IUiDispatcher _dispatcher;

    public WpfAppShutdown(IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _dispatcher = dispatcher;
    }

    public void Shutdown() =>
        _dispatcher.Post(() => System.Windows.Application.Current?.Shutdown());
}
