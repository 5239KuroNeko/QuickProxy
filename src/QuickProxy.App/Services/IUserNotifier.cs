namespace QuickProxy.App.Services;

public enum UserNotificationKind
{
    Info,
    Warning,
    Error,
}

/// <summary>Non-blocking user feedback suitable for tray notifications.</summary>
public interface IUserNotifier
{
    void ShowInfo(string message);

    void ShowWarning(string message);

    void ShowError(string message);
}
