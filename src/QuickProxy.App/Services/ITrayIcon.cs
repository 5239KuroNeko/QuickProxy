using QuickProxy.App.Models;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

/// <summary>
/// Commands hosted by the tray presenter; all implementations are safe to call async-void.
/// </summary>
/// <remarks>
/// Opening any surface (the quick panel, the settings window) is presentation
/// only. The single state-changing command that must never be reached by an
/// accidental click is <see cref="ToggleProxyAsync"/>: the tray icon's left click
/// opens the quick panel instead of calling it.
/// </remarks>
public interface ITrayCommandHost
{
    Task ToggleProxyAsync();

    Task CopyCommandAsync(ShellKind shellKind);

    Task LaunchCmdAsync();

    Task LaunchApplicationAsync(AppEntry entry);

    /// <summary>Opens the settings shell, defaulting to the overview page.</summary>
    void ShowSettings(SettingsPage page = SettingsPage.Overview);

    /// <summary>Opens the tray quick panel (the left-click surface).</summary>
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
    /// Shows or hides the quick panel anchored above the notification area.
    /// Left-clicking the tray icon opens this instead of toggling the proxy, so a
    /// stray click can no longer change the machine's network state.
    /// </summary>
    void ToggleQuickPanel();

    /// <summary>Hides and releases the quick panel; called during shutdown.</summary>
    void CloseQuickPanel();
}