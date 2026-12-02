using QuickProxy.App.Models;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

/// <summary>
/// Commands hosted by the tray presenter; all implementations are safe to call async-void.
/// </summary>
/// <remarks>
/// Left-click on the tray icon calls <see cref="ToggleProxyAsync"/>. The quick
/// panel remains available from the right-click menu via <see cref="ShowQuickPanel"/>.
/// </remarks>
public interface ITrayCommandHost
{
    Task ToggleProxyAsync();

    Task CopyCommandAsync(ShellKind shellKind);

    Task LaunchCmdAsync();

    Task LaunchApplicationAsync(AppEntry entry);

    /// <summary>Opens the settings shell, defaulting to the overview page.</summary>
    void ShowSettings(SettingsPage page = SettingsPage.Overview);

    /// <summary>Opens the tray quick panel (right-click menu entry).</summary>
    void ShowQuickPanel();

    /// <summary>
    /// Re-reads the system proxy state. Used by the panel's Refresh action.
    /// </summary>
    Task RefreshProxyAsync();

    Task ToggleAutoStartAsync();

    Task RequestExitAsync();

    /// <summary>The newest menu model, which the panel is rebuilt from.</summary>
    TrayMenuViewModel CurrentMenu { get; }

    /// <summary>The command surface the panel's view model binds to.</summary>
    ISettingsShell Shell { get; }
}

public interface ITrayIcon : IDisposable
{
    void AttachCommands(ITrayCommandHost host);

    void Update(TrayMenuViewModel menu);

    void ShowBalloon(string message, UserNotificationKind kind);

    /// <summary>
    /// Shows or hides the quick panel. Invoked from the right-click menu, not
    /// from a tray left-click (left-click toggles the system proxy).
    /// </summary>
    void ToggleQuickPanel();

    /// <summary>Hides and releases the quick panel; called during shutdown.</summary>
    void CloseQuickPanel();
}