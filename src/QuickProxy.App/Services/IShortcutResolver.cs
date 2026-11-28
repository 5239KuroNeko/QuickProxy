namespace QuickProxy.App.Services;

/// <summary>
/// Turns a dropped or browsed path into a launchable .exe target. Shortcuts
/// (.lnk) are resolved; plain executables pass through.
/// </summary>
public interface IShortcutResolver
{
    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="path"/> is a .exe or a
    /// .lnk that points at a .exe. On failure the path is not a supported launch
    /// target (folder, script, broken shortcut, etc.).
    /// </summary>
    bool TryResolve(string path, out ResolvedLaunchTarget target);
}

/// <summary>Facts taken from an .exe path or from a resolved .lnk.</summary>
/// <param name="ExecutablePath">Absolute or as-provided .exe path to launch.</param>
/// <param name="DisplayName">Suggested row name (file or shortcut stem).</param>
/// <param name="WorkingDirectory">Preferred cwd; null means "use the exe folder".</param>
/// <param name="Arguments">Optional arguments copied from the shortcut.</param>
public readonly record struct ResolvedLaunchTarget(
    string ExecutablePath,
    string DisplayName,
    string? WorkingDirectory,
    string Arguments);
