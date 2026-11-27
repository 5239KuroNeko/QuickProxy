namespace QuickProxy.Core.Contracts;

/// <summary>
/// The saved window-theme choice. <see cref="System"/> snapshots the current
/// Windows app theme at apply time; this app does not implement a live
/// follow-system switch, and the settings page says so.
/// </summary>
public enum WindowThemePreference
{
    System,

    Light,

    Dark,
}
