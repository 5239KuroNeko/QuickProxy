using System.Diagnostics;
using System.IO;
using QuickProxy.App.Models;
using QuickProxy.App.ViewModels;
using QuickProxy.App.Views;
using QuickProxy.Core.Contracts;
using UiResources = QuickProxy.App.Properties.Resources;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Point = System.Windows.Point;

namespace QuickProxy.App.Services;

/// <summary>
/// Windows notification-area presenter. WinForms is used only for the NotifyIcon
/// shell and balloon; the context menu itself is a real WPF ContextMenu, and the
/// quick panel is a real WPF window. All notification-area events are marshalled
/// onto the WPF dispatcher before UI or controller commands run.
/// </summary>
/// <remarks>
/// Click semantics follow the redesign:
/// <list type="bullet">
///   <item>left click opens the quick panel (it does NOT toggle the proxy),</item>
///   <item>double click opens the settings window,</item>
///   <item>right click keeps the compact menu with the explicit on/off item.</item>
/// </list>
/// The only ways to change the system proxy are the menu item and the panel's
/// explicitly labelled button.
/// </remarks>
public sealed class TrayIcon : ITrayIcon
{
    private const string TooltipTitle = "QuickProxy";
    private const int MaxTooltipLength = 120;

    private readonly IUiDispatcher _dispatcher;
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Dictionary<ProxyMenuState, Drawing.Icon> _icons = [];
    private readonly FluentTrayMenu _menu;
    private ITrayCommandHost? _host;
    private QuickPanelWindow? _panel;
    private TrayMenuViewModel? _pendingPanelMenu;
    private bool _disposed;

    // The notification area raises MouseUp twice for one double click. A short
    // timer collapses the first click's panel open so a double click does not
    // flash the panel before opening settings.
    private readonly Forms.Timer _singleClickTimer;

    public TrayIcon(IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _dispatcher = dispatcher;

        _icons[ProxyMenuState.Enabled] = LoadIcon("quickproxy-enabled.ico");
        _icons[ProxyMenuState.Disabled] = LoadIcon("quickproxy-disabled.ico");
        _icons[ProxyMenuState.Unknown] = LoadIcon("quickproxy-unknown.ico");

        _menu = new FluentTrayMenu(new TrayMenuPlatform());

        _singleClickTimer = new Forms.Timer { Interval = SystemInformation.DoubleClickTime };
        _singleClickTimer.Tick += OnSingleClickElapsed;

        _notifyIcon = new Forms.NotifyIcon
        {
            Visible = true,
            Icon = _icons[ProxyMenuState.Unknown],
            Text = UiResources.TrayRestoringStatus,
        };
        // MouseUp (not MouseClick) so left and right releases are handled
        // symmetrically and the double-click timer can swallow the first click.
        _notifyIcon.MouseUp += OnMouseUp;
        _notifyIcon.DoubleClick += OnDoubleClick;
    }

    public void AttachCommands(ITrayCommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _host = host;
        _menu.AttachCommands(host);
    }

    public void Update(TrayMenuViewModel menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        if (_disposed)
        {
            return;
        }

        _notifyIcon.Icon = _icons[menu.State];
        _notifyIcon.Text = Truncate(menu.Tooltip, MaxTooltipLength);

        // While the menu is open this coalesces to the newest snapshot and is
        // installed only after the actual WPF menu closes.
        _menu.Publish(menu);

        // Keep an open panel honest: if the state changed while it was visible,
        // rebuild it from the same model the icon is using.
        if (_panel is { IsVisible: true })
        {
            _pendingPanelMenu = menu;
            RefreshPanel(menu);
        }
    }

    public void ShowBalloon(string message, UserNotificationKind kind)
    {
        ArgumentNullException.ThrowIfNull(message);

        _dispatcher.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            _notifyIcon.BalloonTipTitle = TooltipTitle;
            _notifyIcon.BalloonTipText = Truncate(message, 255);
            _notifyIcon.BalloonTipIcon = kind switch
            {
                UserNotificationKind.Info => Forms.ToolTipIcon.Info,
                UserNotificationKind.Warning => Forms.ToolTipIcon.Warning,
                UserNotificationKind.Error => Forms.ToolTipIcon.Error,
                _ => Forms.ToolTipIcon.None,
            };
            _notifyIcon.ShowBalloonTip(4000);
        });
    }

    public void ToggleQuickPanel() => _dispatcher.Post(ToggleQuickPanelFromTray);

    public void CloseQuickPanel() => _dispatcher.Post(ClosePanel);
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _singleClickTimer.Stop();
        _singleClickTimer.Tick -= OnSingleClickElapsed;
        _singleClickTimer.Dispose();

        _notifyIcon.Visible = false;
        _notifyIcon.MouseUp -= OnMouseUp;
        _notifyIcon.DoubleClick -= OnDoubleClick;
        _menu.Dispose();
        ClosePanel();
        _notifyIcon.Dispose();
        foreach (var icon in _icons.Values)
        {
            icon.Dispose();
        }
    }

    private void OnMouseUp(object? sender, Forms.MouseEventArgs e)
    {
        switch (e.Button)
        {
            case Forms.MouseButtons.Right:
                _dispatcher.Post(OpenMenuFromTray);
                break;

            case Forms.MouseButtons.Left:
                // Defer: a second click within the double-click window means the
                // user wanted settings, not the panel.
                _singleClickTimer.Stop();
                _singleClickTimer.Start();
                break;
        }
    }

    private void OnDoubleClick(object? sender, EventArgs e)
    {
        // Cancel the pending single click, then open settings.
        _singleClickTimer.Stop();
        _dispatcher.Post(() =>
        {
            if (_disposed || _host is null)
            {
                return;
            }

            ClosePanel();
            _host.ShowSettings(SettingsPage.Overview);
        });
    }

    private void OnSingleClickElapsed(object? sender, EventArgs e)
    {
        _singleClickTimer.Stop();
        _dispatcher.Post(ToggleQuickPanelFromTray);
    }

    private void ToggleQuickPanelFromTray()
    {
        if (_disposed || _host is null)
        {
            return;
        }

        if (_panel is { IsVisible: true })
        {
            ClosePanel();
            return;
        }

        _menu.CloseMenu();
        OpenPanel();
    }

    private void OpenPanel()
    {
        if (_disposed || _host is null)
        {
            return;
        }

        var model = _pendingPanelMenu ?? _host.CurrentMenu;
        if (model is null)
        {
            return;
        }

        _panel ??= CreatePanel();
        if (_panel is null)
        {
            return;
        }

        try
        {
            _panel.ShowPanel(
                new QuickPanelViewModel(model, _host.Shell),
                CursorInScreenCoordinates());
        }
        catch (Exception exception)
        {
            // A panel that cannot be shown must never take the tray down; the
            // user can still reach everything from the right-click menu.
            Debug.WriteLine($"QuickProxy could not show the quick panel: {exception}");
            ClosePanel();
        }
    }

    private QuickPanelWindow? CreatePanel()
    {
        try
        {
            var panel = new QuickPanelWindow();
            panel.PanelDismissed += (_, _) => _pendingPanelMenu = null;
            return panel;
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"QuickProxy could not create the quick panel: {exception}");
            return null;
        }
    }

    private void RefreshPanel(TrayMenuViewModel menu)
    {
        if (_panel is null || _host is null)
        {
            return;
        }

        _panel.UpdatePanel(new QuickPanelViewModel(menu, _host.Shell));
    }

    private void ClosePanel()
    {
        if (_panel is null)
        {
            return;
        }

        if (_panel.IsVisible)
        {
            _panel.Hide();
        }

        _pendingPanelMenu = null;
    }

    private static Point CursorInScreenCoordinates()
    {
        var cursor = Forms.Cursor.Position;
        return new Point(cursor.X, cursor.Y);
    }

    private void OpenMenuFromTray()
    {
        if (_disposed)
        {
            return;
        }

        if (_menu.IsOpen)
        {
            _menu.CloseMenu();
            return;
        }

        // Opening never invokes ToggleProxyAsync or any other host command.
        ClosePanel();
        _menu.ShowAtCursor();
    }

    private static string Truncate(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];

    private static Drawing.Icon LoadIcon(string assetName)
    {
        try
        {
            var resource = System.Windows.Application.GetResourceStream(
                new Uri(
                    $"pack://application:,,,/QuickProxy.App;component/assets/{assetName}",
                    UriKind.Absolute));
            if (resource?.Stream is { } stream)
            {
                using (stream)
                {
                    return new Drawing.Icon(stream);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UriFormatException)
        {
            Debug.WriteLine($"QuickProxy could not load tray icon '{assetName}': {exception}");
        }

        return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
    }
}