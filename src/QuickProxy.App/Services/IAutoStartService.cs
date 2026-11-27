namespace QuickProxy.App.Services;

/// <summary>
/// Per-user auto-start registration. Implementations own the side effect (the
/// Startup-folder shortcut in production); view models and controllers depend on
/// this abstraction so tests never read or modify the real startup folder.
/// </summary>
public interface IAutoStartService
{
    /// <summary>Whether an auto-start registration currently exists.</summary>
    bool IsEnabled();

    /// <summary>Create or replace the registration.</summary>
    /// <param name="executablePath">Full path of the executable to register.</param>
    /// <param name="delaySeconds">Delay before the tray appears after sign-in.</param>
    void Enable(string executablePath, int delaySeconds);

    /// <summary>Remove the registration; harmless when none exists.</summary>
    void Disable();
}
