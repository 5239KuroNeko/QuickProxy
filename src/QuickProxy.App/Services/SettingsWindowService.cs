using QuickProxy.App.Services;
using QuickProxy.App.ViewModels;

namespace QuickProxy.App.Services;

/// <summary>Host abstraction for the settings window, testable without WPF.</summary>
public interface ISettingsWindowSurface : ISettingsWindow
{
    /// <summary>Opens a specific page in the shell.</summary>
    void NavigateTo(SettingsPage page);
}

/// <summary>
/// A settings window close request hides the window; only the explicit tray Exit
/// path is allowed to end the process. This is testable without a WPF window.
/// </summary>
public sealed class SettingsWindowController
{
    private readonly ISettingsWindow _window;

    public SettingsWindowController(ISettingsWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _window = window;
        _window.Closing += OnClosing;
    }

    public bool AllowClose { get; set; }

    public void Show()
    {
        _window.Show();
        _window.Activate();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (AllowClose)
        {
            return;
        }

        e.Cancel = true;
        _window.Hide();
    }
}

/// <summary>
/// Creates the settings window at most once and reuses it when the tray asks to
/// open settings again, so closing/reopening cannot duplicate subscriptions.
/// </summary>
public sealed class SettingsWindowService : ISettingsWindowService
{
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<ISettingsWindow> _windowFactory;
    private ISettingsWindow? _window;
    private SettingsWindowController? _controller;

    public SettingsWindowService(IUiDispatcher dispatcher, Func<ISettingsWindow> windowFactory)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(windowFactory);

        _dispatcher = dispatcher;
        _windowFactory = windowFactory;
    }

    public void ShowSettings(SettingsViewModel viewModel) => ShowSettings(viewModel, SettingsPage.Overview);

    public void ShowSettings(SettingsViewModel viewModel, SettingsPage page)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        _dispatcher.Post(() =>
        {
            if (_window is null)
            {
                _window = _windowFactory();
                _controller = new SettingsWindowController(_window);
            }

            _window.DataContext = viewModel;

            // Navigation happens before Show so a newly created window never
            // flashes the overview before switching to the requested page.
            (_window as ISettingsWindowSurface)?.NavigateTo(page);
            _controller!.Show();
        });
    }

    public void PrepareForShutdown()
    {
        _dispatcher.Post(() => _controller?.AllowClose = true);
    }
}