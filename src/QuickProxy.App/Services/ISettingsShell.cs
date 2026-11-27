using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

/// <summary>
/// The command surface a settings/panel view model drives. The shell
/// (<see cref="Controller.AppController"/>) implements it, so the view models stay
/// testable without a tray, a registry, or a live system proxy.
/// </summary>
/// <remarks>
/// Every member mirrors an existing controller path; nothing here introduces a
/// new authority. In particular there is no "write the system proxy silently"
/// operation: <see cref="ToggleProxyAsync"/> goes through the same coordinator
/// (and therefore the same address-conflict confirmation) as the tray command.
/// </remarks>
public interface ISettingsShell
{
    /// <summary>
    /// Re-reads the real system proxy state. A failed read surfaces as unknown
    /// through the shell's normal snapshot callbacks; it is never swallowed.
    /// </summary>
    Task RefreshProxyStateAsync(CancellationToken cancellationToken);

    /// <summary>Turns the system proxy on or off, or retries when the state is unknown.</summary>
    Task ToggleProxyAsync(CancellationToken cancellationToken);

    /// <summary>Copies a proxy environment-variable command for one terminal.</summary>
    Task CopyCommandAsync(ShellKind shellKind);

    /// <summary>Starts a saved application with the proxy environment injected.</summary>
    Task LaunchApplicationAsync(AppEntry entry);

    /// <summary>Opens settings on a specific page, used by in-page cross links.</summary>
    void ShowSettings(SettingsPage page);

    /// <summary>Applies a theme choice immediately, before the draft is saved.</summary>
    void ApplyThemePreview(WindowThemePreference preference);

    /// <summary>
    /// Runs the verified exit sequence (close the proxy, then terminate). The
    /// panel and settings surfaces never decide on their own that it is safe to
    /// end the process.
    /// </summary>
    Task RequestExitAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The five task pages of the settings shell. Each screen serves exactly one
/// primary task, which is the structural change the redesign asks for.
/// </summary>
public enum SettingsPage
{
    Overview,

    Proxy,

    Applications,

    Startup,

    Help,
}