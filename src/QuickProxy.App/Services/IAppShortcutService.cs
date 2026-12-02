using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Services;

public enum AppShortcutLocation
{
    Desktop,
    StartMenu,
}

/// <summary>Creates per-app shortcuts that relaunch through QuickProxy.</summary>
public interface IAppShortcutService
{
    /// <summary>
    /// Writes or overwrites a shortcut for <paramref name="entry"/>. Returns the
    /// absolute .lnk path that was written.
    /// </summary>
    string Create(AppEntry entry, AppShortcutLocation location);
}
