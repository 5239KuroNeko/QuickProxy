using QuickProxy.App.Models;

namespace QuickProxy.App.Services;

public sealed class TrayUserNotifier : IUserNotifier
{
    private readonly ITrayIcon _tray;

    public TrayUserNotifier(ITrayIcon tray)
    {
        ArgumentNullException.ThrowIfNull(tray);
        _tray = tray;
    }

    public void ShowInfo(string message) => _tray.ShowBalloon(message, UserNotificationKind.Info);

    public void ShowWarning(string message) => _tray.ShowBalloon(message, UserNotificationKind.Warning);

    public void ShowError(string message) => _tray.ShowBalloon(message, UserNotificationKind.Error);
}
